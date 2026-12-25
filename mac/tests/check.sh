#!/bin/bash
# Measures the recordings that e2e.swift made on a 4:3 screen. Usage: check.sh <folder>
set -uo pipefail
f=$1/recording.mp4 failed=0
check() { if [ "$2" = 1 ]; then echo "PASS  $1: $3"; else echo "FAIL  $1: $3"; failed=1; fi; }
get() { ffprobe -v error -count_packets -select_streams "$1" -show_entries stream="$2" -of csv=p=0 "$f"; }
is() { awk "BEGIN{print ($1)?1:0}"; }

size=$(get v width,height); codec=$(get v codec_name,codec_tag_string); sound=$(get a codec_name,sample_rate)
v=$(get v duration); a=$(get a duration); n=$(get v nb_read_packets)
fps=$(awk "BEGIN{printf \"%.2f\", $n/$v}")
check "Size" "$([ "$size" = 1920,1080 ] && echo 1)" "$size"
check "Codec" "$([[ $codec == hevc,hvc1 || $codec == h264,avc1 ]] && echo 1)" "$codec"
check "Sound" "$([ "$sound" = aac,48000 ] && echo 1)" "$sound"
check "Frame rate" "$(is "$fps>59.9 && $fps<60.1")" "$fps fps"
check "Picture and sound equally long" "$(is "$v-$a<0.1 && $a-$v<0.1")" "picture $v s, sound $a s"
check "Pause is left out" "$(is "$v>38 && $v<48")" "$v s"

sync() {
flashes=$(ffmpeg -v error -i "$1" -vf "crop=60:60:300:150,scale=1:1,format=gray,signalstats,metadata=print:key=lavfi.signalstats.YAVG:file=-" -an -f null - |
    paste - - | awk '{split($3,t,":");split($4,y,"=");if(y[2]<100&&p>=100)print t[2];p=y[2]}')
beeps=$(ffmpeg -hide_banner -i "$1" -vn -af 'silencedetect=n=-35dB:d=0.3' -f null - 2>&1 | grep -oE 'silence_end: [0-9.]+' | cut -d' ' -f2)
# A beep can be missing where the pause cut the video, so far-away pairs do not count.
offsets=$(for x in $flashes; do for y in $beeps; do awk "BEGIN{d=($y-$x)*1000;if(d<1000&&d>-1000)printf \"%.0f\n\",d}"; done | awk '{m=$1<0?-$1:$1;if(NR==1||m<b){b=m;v=$1}}END{if(NR)print v}'; done)
echo "beep minus flash, ms:" $offsets
count=$(echo "$offsets" | grep -c .)
check "$2: beeps recorded" "$(is "$count>=$3")" "$count pairs"
# GitHub's virtual screen draws late or skips some flashes, so one pair says little. The middle one counts.
middle=$(echo "$offsets" | sort -n | awk '{a[NR]=$1}END{print a[int((NR+1)/2)]}')
check "$2: in sync" "$(is "${middle:-999}<200 && ${middle:-999}>-200")" "$middle ms in the middle"
# The page beeps every 2 s. When it is late once, the next beep is on time again, 4 s after the one before. Sound that
# the recorder loses moves all later beeps, as the pause does. The end of the file is not a beep.
end=$(ffprobe -v error -show_entries format=duration -of csv=p=0 "$1")
uneven=$(echo "$beeps" | awk -v end="$end" 'function off(d){return d>0.02||d<-0.02} $1>end-0.05{next}
    NR>1&&off($1-p-2)&&(NR==2||off($1-q-4)){n++}{q=p;p=$1}END{print n+0}')
check "$2: steady" "$(is "$uneven<=$4")" "$uneven breaks in the rhythm"
}
sync "$f" "Computer sound" 12 2
sync "$1/microphone.mp4" "Microphone" 4 1
ffmpeg -v error -y -ss 15 -i "$f" -frames:v 1 "$1/frame.png"
exit $failed
