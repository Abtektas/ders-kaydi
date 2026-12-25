import CoreMedia

/// Keeps the last seconds of one sound source, with every sample at the moment it was heard. Every sound card runs
/// slightly fast or slow, so simply appending packets would let the sound drift away from the picture.
/// Moments are counted in samples of the computer's clock.
final class SoundBuffer {
    static let rate = 48000
    private let capacity = rate * 10
    private let gap = rate / 50        // 20 ms: more than this is a real pause
    private let drift = rate / 200     // 5 ms: corrected one sample at a time, which nobody hears

    private lazy var samples = [Float](repeating: 0, count: capacity * 2)
    private var end = 0                // Everything before this moment is in the buffer.
    private var averageLag = 0.0
    private var peak: Float = 0

    /// The loudest sample (0 to 1) since the last call.
    func takePeak() -> Float {
        defer { peak = 0 }
        return peak
    }

    /// Adds this source to a stereo mix that begins at the given moment. Missing sound counts as silence.
    func add(to mix: inout [Float], from start: Int) {
        let from = max(start, end - capacity), to = min(start + mix.count / 2, end)
        guard from < to else { return }
        for at in from..<to {
            let i = at % capacity * 2, o = (at - start) * 2
            mix[o] += samples[i]
            mix[o + 1] += samples[i + 1]
        }
    }

    /// Takes 32-bit float sound at 48 kHz, in one or more channels. `heard` is in seconds of the computer's clock.
    func store(_ packet: CMSampleBuffer, heard: Double) {
        guard let format = packet.formatDescription?.audioStreamBasicDescription, heard.isFinite, heard > 0 else { return }
        let planar = format.mFormatFlags & kAudioFormatFlagIsNonInterleaved != 0
        let channels = Int(format.mChannelsPerFrame), count = packet.numSamples
        try? packet.withAudioBufferList { list, _ in
            guard let first = list.first?.mData?.assumingMemoryBound(to: Float.self), channels > 0 else { return }
            let step = planar ? 1 : channels
            let right = channels < 2 ? first
                : planar ? (list.count > 1 ? list[1].mData?.assumingMemoryBound(to: Float.self) ?? first : first)
                : first + 1
            place(count, at: Int(heard * Double(Self.rate))) { (first[$0 * step], right[$0 * step]) }
        }
    }

    private func place(_ count: Int, at heard: Int, sample: (Int) -> (Float, Float)) {
        guard count > 0 else { return }
        var first = 0
        let lag = heard - end
        if lag > gap {
            for at in max(end, heard - capacity)..<heard { put(at, (0, 0)) }
            end = heard
            averageLag = 0
        } else if lag < -gap {
            first = min(count, -lag)
            averageLag = 0
        } else {
            averageLag += (Double(lag) - averageLag) * 0.02
            if averageLag < -Double(drift) {
                first = 1
            } else if averageLag > Double(drift) {
                put(end, sample(0))
                end += 1
            }
        }
        for i in first..<max(first, count) {
            let value = sample(i)
            peak = max(peak, abs(value.0), abs(value.1))
            put(end, value)
            end += 1
        }
    }

    private func put(_ at: Int, _ value: (Float, Float)) {
        let i = at % capacity * 2
        samples[i] = value.0
        samples[i + 1] = value.1
    }
}
