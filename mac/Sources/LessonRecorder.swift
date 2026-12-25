import AVFoundation
import ScreenCaptureKit

struct RecorderError: LocalizedError {
    let errorDescription: String?
    init(_ message: String) { errorDescription = message }
}

/// Records one screen as a 1080p, 60 fps MP4. The file is written in small complete pieces, so it survives a crash.
/// Everything is counted in frames of 1/60 s, also the sound (800 samples each), so the two cannot come apart.
/// All state belongs to `queue`.
final class LessonRecorder: NSObject, @unchecked Sendable {
    private static let width = 1920, height = 1080, fps = 60
    private static let samplesPerFrame = SoundBuffer.rate / fps

    // Pictures and sound arrive a little late. Waiting this long means that nothing is still on its way.
    private static let pictureDelay = 0.15, soundDelay = 0.3

    private let queue = DispatchQueue(label: "Recorder", qos: .userInteractive)
    private let file: URL
    private let displayID: CGDirectDisplayID
    private let microphoneID: String?
    private let computerSound: Bool
    private let hiddenWindow: CGWindowID

    private let writer: AVAssetWriter
    private let videoInput: AVAssetWriterInput
    private let pixels: AVAssetWriterInputPixelBufferAdaptor
    private var soundInput: AVAssetWriterInput?
    private var soundFormat: CMAudioFormatDescription?

    private var stream: SCStream?
    private var microphone: AVCaptureSession?
    private let microphoneSound = SoundBuffer(), systemSound = SoundBuffer()
    private var observer: NSObjectProtocol?
    private var timer: DispatchSourceTimer?

    private var picture: CVPixelBuffer?
    private var stretchStart: Double?       // When the current stretch between two pauses began. Nil while paused.
    private var stretchEnd: Int?            // Its length, once a pause is asked for.
    private var framesBefore = 0            // Length of the earlier stretches.
    private var pictures = 0, sounds = 0    // Written frames of the current stretch.
    private var stretchDone: CheckedContinuation<Void, Never>?
    private var isOver = false

    /// Called when the user ends the capture from the macOS menu bar, or when the file can no longer be written.
    var onEnded: (@Sendable () -> Void)?

    /// `hiddenWindow` stays out of the video.
    init(file: URL, displayID: CGDirectDisplayID, microphoneID: String?, computerSound: Bool, hiddenWindow: CGWindowID) throws {
        self.file = file
        self.displayID = displayID
        self.microphoneID = microphoneID
        self.computerSound = computerSound
        self.hiddenWindow = hiddenWindow

        writer = try AVAssetWriter(outputURL: file, fileType: .mp4)
        writer.movieFragmentInterval = CMTime(value: 2, timescale: 1)
        let h265 = Self.videoSettings(.hevc)
        let settings = writer.canApply(outputSettings: h265, forMediaType: .video) ? h265 : Self.videoSettings(.h264)
        videoInput = AVAssetWriterInput(mediaType: .video, outputSettings: settings)
        videoInput.expectsMediaDataInRealTime = true
        pixels = AVAssetWriterInputPixelBufferAdaptor(assetWriterInput: videoInput, sourcePixelBufferAttributes: nil)
        writer.add(videoInput)
        if microphoneID != nil || computerSound {
            let input = AVAssetWriterInput(mediaType: .audio, outputSettings: [
                AVFormatIDKey: kAudioFormatMPEG4AAC, AVSampleRateKey: SoundBuffer.rate,
                AVNumberOfChannelsKey: 2, AVEncoderBitRateKey: 192_000,
            ])
            input.expectsMediaDataInRealTime = true
            writer.add(input)
            soundInput = input
            soundFormat = try CMAudioFormatDescription(audioStreamBasicDescription: AudioStreamBasicDescription(
                mSampleRate: Double(SoundBuffer.rate), mFormatID: kAudioFormatLinearPCM,
                mFormatFlags: kAudioFormatFlagIsFloat | kAudioFormatFlagIsPacked,
                mBytesPerPacket: 8, mFramesPerPacket: 1, mBytesPerFrame: 8, mChannelsPerFrame: 2, mBitsPerChannel: 32,
                mReserved: 0))
        }
        super.init()
    }

    // The quality is on the generous side, so that small text stays sharp.
    private static func videoSettings(_ codec: AVVideoCodecType) -> [String: Any] {
        [
            AVVideoCodecKey: codec, AVVideoWidthKey: width, AVVideoHeightKey: height,
            AVVideoColorPropertiesKey: [
                AVVideoColorPrimariesKey: AVVideoColorPrimaries_ITU_R_709_2,
                AVVideoTransferFunctionKey: AVVideoTransferFunction_ITU_R_709_2,
                AVVideoYCbCrMatrixKey: AVVideoYCbCrMatrix_ITU_R_709_2,
            ],
            AVVideoCompressionPropertiesKey: [
                AVVideoQualityKey: 0.7, AVVideoExpectedSourceFrameRateKey: fps, AVVideoMaxKeyFrameIntervalKey: fps * 2,
                AVVideoAllowFrameReorderingKey: false,
            ] as [String: Any],
        ]
    }

    struct Status {
        var elapsed = 0.0, microphonePeak: Float = 0, seesScreen = true
    }

    /// The microphone peak covers the time since the last call.
    func status() -> Status {
        queue.sync {
            Status(elapsed: Double(framesBefore + pictures) / Double(Self.fps),
                   microphonePeak: microphoneSound.takePeak(), seesScreen: stream != nil)
        }
    }

    /// Returns once the first picture is there and recording has begun.
    func start() async throws {
        guard writer.startWriting() else { throw writer.error ?? RecorderError("Video dosyası açılamadı.") }
        writer.startSession(atSourceTime: .zero)
        try await startStream()
        for _ in 0..<100 where queue.sync(execute: { picture == nil }) {
            try await Task.sleep(nanoseconds: 100_000_000)
        }
        guard queue.sync(execute: { picture != nil }) else { throw RecorderError("Ekran görüntüsü alınamadı.") }
        if microphoneID != nil {
            queue.sync { startMicrophone() }
            // A microphone that was unplugged comes back by itself.
            observer = NotificationCenter.default.addObserver(forName: AVCaptureDevice.wasConnectedNotification,
                                                              object: nil, queue: nil) { [weak self] note in
                guard let self, (note.object as? AVCaptureDevice)?.uniqueID == microphoneID else { return }
                queue.async { self.startMicrophone() }
            }
        }
        queue.sync {
            let timer = DispatchSource.makeTimerSource(queue: queue)
            timer.schedule(deadline: .now(), repeating: .milliseconds(20))
            timer.setEventHandler { [weak self] in self?.tick() }
            timer.activate()
            self.timer = timer
            stretchStart = Self.now
        }
    }

    func resume() {
        queue.sync { stretchStart = Self.now }
    }

    /// Returns when everything up to this moment is written.
    func pause() async {
        await withCheckedContinuation { done in
            queue.async { [self] in
                guard let start = stretchStart, writer.status == .writing else { return done.resume() }
                stretchEnd = max(pictures, sounds, Int((Self.now - start) * Double(Self.fps)))
                stretchDone = done
            }
        }
    }

    /// Completes the file. After an error the file is still playable up to its last seconds.
    func finish() async throws {
        await pause()
        await stopCapture()
        guard writer.status == .writing else { throw writer.error ?? RecorderError("Video dosyası yazılamadı.") }
        writer.endSession(atSourceTime: queue.sync { time(framesBefore) })
        videoInput.markAsFinished()
        soundInput?.markAsFinished()
        await writer.finishWriting()
        if writer.status != .completed { throw writer.error ?? RecorderError("Video dosyası tamamlanamadı.") }
    }

    /// Gives up a recording that did not start, and removes its file.
    func cancel() async {
        await stopCapture()
        writer.cancelWriting()
        try? FileManager.default.removeItem(at: file)
    }

    private func stopCapture() async {
        if let observer { NotificationCenter.default.removeObserver(observer) }
        let (stream, microphone) = queue.sync {
            isOver = true
            timer?.cancel()
            defer { (self.stream, self.microphone) = (nil, nil) }
            return (self.stream, self.microphone)
        }
        microphone?.stopRunning()
        try? await stream?.stopCapture()
    }

    // MARK: - Capture

    private static var now: Double { CMClockGetTime(CMClockGetHostTimeClock()).seconds }

    private func startStream() async throws {
        let content = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
        guard let display = content.displays.first(where: { $0.displayID == displayID }) else {
            throw RecorderError("Kaydedilecek ekran bulunamadı.")
        }
        let filter = SCContentFilter(display: display, excludingWindows: content.windows.filter { $0.windowID == hiddenWindow })
        let config = SCStreamConfiguration()
        config.width = Self.width
        config.height = Self.height
        // MacBook screens are taller than 16:9. The whole screen is kept, with black at the sides.
        let scale = min(Double(Self.width) / Double(display.width), Double(Self.height) / Double(display.height))
        let w = (Double(display.width) * scale / 2).rounded() * 2, h = (Double(display.height) * scale / 2).rounded() * 2
        config.destinationRect = CGRect(x: ((Double(Self.width) - w) / 2).rounded(), y: ((Double(Self.height) - h) / 2).rounded(),
                                        width: w, height: h)
        config.scalesToFit = true
        config.captureResolution = .best
        config.backgroundColor = .black
        config.pixelFormat = kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange
        config.colorMatrix = CGDisplayStream.yCbCrMatrix_ITU_R_709_2
        config.colorSpaceName = CGColorSpace.sRGB
        config.minimumFrameInterval = CMTime(value: 1, timescale: CMTimeScale(Self.fps))
        config.queueDepth = 8
        config.showsCursor = true
        config.capturesAudio = computerSound
        config.excludesCurrentProcessAudio = true
        config.sampleRate = SoundBuffer.rate
        config.channelCount = 2

        let stream = SCStream(filter: filter, configuration: config, delegate: self)
        try stream.addStreamOutput(self, type: .screen, sampleHandlerQueue: queue)
        if computerSound { try stream.addStreamOutput(self, type: .audio, sampleHandlerQueue: queue) }
        try await stream.startCapture()
        let tooLate = queue.sync {
            if !isOver { self.stream = stream }
            return isOver
        }
        if tooLate { try? await stream.stopCapture() }
    }

    /// macOS ends the capture when a screen is unplugged, for example. Meanwhile the last picture stays in the video
    /// and the microphone goes on.
    private func restartStream() {
        Task {
            while queue.sync(execute: { !isOver && stream == nil }) {
                try? await Task.sleep(nanoseconds: 1_000_000_000)
                if queue.sync(execute: { isOver }) { return }
                try? await startStream()
            }
        }
    }

    private func startMicrophone() {
        microphone?.stopRunning()
        microphone = nil
        guard !isOver, let microphoneID, let device = AVCaptureDevice(uniqueID: microphoneID),
              let input = try? AVCaptureDeviceInput(device: device) else { return }
        let session = AVCaptureSession(), output = AVCaptureAudioDataOutput()
        output.audioSettings = [
            AVFormatIDKey: kAudioFormatLinearPCM, AVSampleRateKey: SoundBuffer.rate, AVNumberOfChannelsKey: 1,
            AVLinearPCMBitDepthKey: 32, AVLinearPCMIsFloatKey: true, AVLinearPCMIsBigEndianKey: false,
            AVLinearPCMIsNonInterleaved: false,
        ]
        output.setSampleBufferDelegate(self, queue: queue)
        guard session.canAddInput(input), session.canAddOutput(output) else { return }
        session.addInput(input)
        session.addOutput(output)
        microphone = session
        // This call blocks, and pictures must not wait for it.
        DispatchQueue.global().async { session.startRunning() }
    }

    // MARK: - Writing

    private func time(_ frame: Int) -> CMTime { CMTime(value: CMTimeValue(frame), timescale: CMTimeScale(Self.fps)) }

    private func tick() {
        guard stretchStart != nil, !isOver else { return }
        guard writer.status == .writing else {
            isOver = true
            stretchDone?.resume()
            stretchDone = nil
            onEnded?()
            return
        }
        let now = Self.now
        writePictures(before: now - Self.pictureDelay)
        writeSound(before: now - Self.soundDelay)
        if let end = stretchEnd, pictures >= end, sounds >= end || soundInput == nil {
            framesBefore += end
            (pictures, sounds) = (0, 0)
            (stretchStart, stretchEnd) = (nil, nil)
            stretchDone?.resume()
            stretchDone = nil
        }
    }

    /// macOS only sends a picture when something changed. The last one is repeated to keep the rate at exactly 60.
    private func writePictures(before limit: Double) {
        guard let start = stretchStart, let picture else { return }
        while pictures < stretchEnd ?? .max, start + Double(pictures) / Double(Self.fps) < limit,
              writer.status == .writing, videoInput.isReadyForMoreMediaData {
            guard pixels.append(picture, withPresentationTime: time(framesBefore + pictures)) else { return }
            pictures += 1
        }
    }

    private func writeSound(before limit: Double) {
        guard let start = stretchStart, let soundInput else { return }
        while sounds < stretchEnd ?? .max, start + Double(sounds + 1) / Double(Self.fps) < limit,
              writer.status == .writing, soundInput.isReadyForMoreMediaData {
            var mix = [Float](repeating: 0, count: Self.samplesPerFrame * 2)
            let from = Int(start * Double(SoundBuffer.rate)) + sounds * Self.samplesPerFrame
            microphoneSound.add(to: &mix, from: from)
            systemSound.add(to: &mix, from: from)
            for i in mix.indices { mix[i] = max(-1, min(1, mix[i])) }
            guard let packet = soundPacket(mix, at: framesBefore + sounds), soundInput.append(packet) else { return }
            sounds += 1
        }
    }

    private func soundPacket(_ mix: [Float], at frame: Int) -> CMSampleBuffer? {
        guard let soundFormat, let block = try? CMBlockBuffer(length: mix.count * 4),
              (try? mix.withUnsafeBytes { try block.replaceDataBytes(with: $0) }) != nil else { return nil }
        return try? CMSampleBuffer(
            dataBuffer: block, formatDescription: soundFormat, numSamples: mix.count / 2,
            presentationTimeStamp: CMTime(value: CMTimeValue(frame * Self.samplesPerFrame), timescale: CMTimeScale(SoundBuffer.rate)),
            packetDescriptions: [])
    }
}

extension LessonRecorder: SCStreamOutput, SCStreamDelegate {
    func stream(_ stream: SCStream, didOutputSampleBuffer sample: CMSampleBuffer, of type: SCStreamOutputType) {
        let moment = sample.presentationTimeStamp.seconds
        if type == .audio {
            systemSound.store(sample, heard: moment)
        } else if type == .screen, let image = sample.imageBuffer {
            // Everything before this moment still shows the previous picture.
            if !isOver { writePictures(before: moment) }
            picture = image
        }
    }

    func stream(_ stream: SCStream, didStopWithError error: Error) {
        queue.async { [self] in
            guard !isOver else { return }
            self.stream = nil
            if (error as? SCStreamError)?.code == .userStopped {
                onEnded?()
            } else {
                restartStream()
            }
        }
    }
}

extension LessonRecorder: AVCaptureAudioDataOutputSampleBufferDelegate {
    func captureOutput(_ output: AVCaptureOutput, didOutput sample: CMSampleBuffer, from connection: AVCaptureConnection) {
        var moment = sample.presentationTimeStamp
        if let clock = microphone?.synchronizationClock {
            moment = CMSyncConvertTime(moment, from: clock, to: CMClockGetHostTimeClock())
        }
        microphoneSound.store(sample, heard: moment.seconds)
    }
}
