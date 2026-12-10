#!/usr/bin/env bash
set -euo pipefail
export PATH="/usr/bin:$PATH"
vcbin="$(dirname "$(command -v cl.exe)")"
export PATH="$vcbin:/usr/bin:$PATH"
if [[ $# != 3 ]]; then
  echo "Usage: $0 <ffmpeg-4.1.11-source> <libvpx-source> <libvpx-arm-library-directory>" >&2
  exit 2
fi

ffmpeg_source=$(cygpath -au "$1")
vpx_headers=$(cygpath -am "$2")
vpx_lib=$(cygpath -am "$3")
if [[ ! -f "$ffmpeg_source/configure" || ! -f "$vpx_headers/vpx/vpx_decoder.h" || ! -f "$vpx_lib/vpx.lib" ]]; then
  echo "FFmpeg source or the ARM UWP libvpx build is missing." >&2
  exit 2
fi

mkdir -p ffmpeg-arm
cd ffmpeg-arm
"$ffmpeg_source/configure" \
  --toolchain=msvc --target-os=win32 --arch=arm --cpu=armv7 \
  --disable-asm --enable-thumb --enable-cross-compile \
  --disable-programs --disable-doc --disable-debug --disable-static \
  --enable-shared --disable-everything --enable-small --enable-network --enable-d3d11va --disable-dxva2 \
  --enable-libvpx --enable-decoder=gif,libvpx_vp9,vp9,mjpeg,mpeg4,mpegvideo,h264,flv,rawvideo,flashsv,flashsv2,nellymoser,adpcm_swf,aac,pcm_alaw,pcm_f32be,pcm_f32le,pcm_f64be,pcm_f64le,pcm_mulaw,pcm_s16be,pcm_s16le,pcm_s24be,pcm_s24le,pcm_s32be,pcm_s32le,pcm_u16be,pcm_u16le,pcm_u24be,pcm_u24le,pcm_u32be,pcm_u32le,pcm_u8 \
  --enable-parser=mpeg4video,mpegaudio,mpegvideo,h261,h264,vp9 \
  --enable-demuxer=gif,mpegvideo,h264,rtsp,flv,mjpeg,rawvideo,mpegts,rm,sdp,mpjpeg,h263,mov,matroska \
  --enable-protocol=file,http,tcp,udp \
  --enable-hwaccel=h264_d3d11va,h264_d3d11va2 \
  --extra-cflags="-MD -DWINAPI_FAMILY=WINAPI_FAMILY_APP -D_WIN32_WINNT=0x0A00 -I$vpx_headers" \
  --extra-ldflags="-APPCONTAINER WindowsApp.lib -libpath:$vpx_lib"
make -j8
mkdir -p runtime
for library in avcodec-58 avdevice-58 avfilter-7 avformat-58 avutil-56 swresample-3 swscale-5; do
  cp "lib${library%-*}/$library.dll" runtime/
done
