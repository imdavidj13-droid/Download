#!/bin/bash
set -euo pipefail
# Cross-build an unmodified FFmpeg release without GPL or optional external codecs.
mkdir -p runtime/licenses
cd ffmpeg-source
git archive --prefix=ffmpeg/ --format=tar.gz HEAD > ../runtime/licenses/ffmpeg-source.tar.gz
git rev-parse HEAD > ../runtime/licenses/ffmpeg-revision.txt
cp COPYING.LGPLv2.1 LICENSE.md ../runtime/licenses/
cp ../packaging/ffmpeg.sh ../runtime/licenses/
./configure --target-os=mingw32 --arch=x86_64 --enable-cross-compile \
  --cross-prefix=x86_64-w64-mingw32- --disable-x86asm --disable-autodetect \
  --disable-doc --disable-debug --disable-network --disable-everything \
  --disable-ffplay --disable-ffprobe --disable-avdevice --enable-ffmpeg \
  --enable-protocol=file --enable-demuxer=mov,mpegts,aac,matroska,mp3 \
  --enable-muxer=mp4,ipod --enable-parser=aac,h264,hevc,mpegaudio,ac3,opus,vp9,av1 \
  --enable-decoder=aac,aac_latm,ac3,eac3,mp3,opus,vorbis,flac,alac \
  --enable-encoder=aac --enable-bsf=aac_adtstoasc,extract_extradata,h264_mp4toannexb,hevc_mp4toannexb \
  --enable-filter=aresample,aformat,anull,format,null,trim,atrim --extra-ldflags=-static
make -j"$(nproc)" ffmpeg.exe
cp ffmpeg.exe ../runtime/
echo 'Lumen runs FFmpeg as a separate executable. FFmpeg is licensed under LGPL 2.1 or later. Source, revision, build script and licence accompany this build. https://ffmpeg.org/' > ../runtime/licenses/NOTICE.txt
