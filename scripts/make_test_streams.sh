#!/bin/sh
# Make the fake provider's streams (dev/test-media), each with its own quality:
#   good.ts 1080p, 60 fps, 5 Mb/s    fair.ts 720p, 30 fps, 2.5 Mb/s    poor.ts 432p, 30 fps, 0.6 Mb/s
# dev/fakestreams/default.conf adds dead.ts (refused) and silent.ts (never answers).
set -eu
cd "$(dirname "$0")/.."
mkdir -p dev/test-media
make() {
    ffmpeg -v error -y -f lavfi -i "$2=size=$3:rate=$4" -f lavfi -i "sine=frequency=$6:sample_rate=48000" -t 180 \
        -c:v libx264 -preset veryfast -pix_fmt yuv420p -g "$4" -b:v "$5" -minrate "$5" -maxrate "$5" -bufsize "$5" -x264-params nal-hrd=cbr \
        -c:a aac -b:a 96k -ac 2 -f mpegts "dev/test-media/$1.ts"
}
make good testsrc2 1920x1080 60 5M 440 &
make fair smptehdbars 1280x720 30 2500k 550 &
make poor testsrc 768x432 30 600k 660 &
wait
