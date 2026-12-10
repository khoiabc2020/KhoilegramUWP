# ARM WebM runtime

Khoilegram uses the FFmpeg 4.1 ABI already used by the UWP client. To enable
transparent VP9 video stickers and GIF playback, supply the matching DLLs from a WebM-enabled
FFmpeg build when packaging ARM.

1. Extract [FFmpeg 4.1.11](https://ffmpeg.org/releases/ffmpeg-4.1.11.tar.xz).
2. Build libvpx 1.16.0 as a static ARM UWP library with the
   [vcpkg libvpx UWP port](https://github.com/microsoft/vcpkg/tree/master/ports/libvpx)
   and Windows SDK 10.0.19041.0. Keep the patched source and the directory
   containing the resulting vpx.lib.
3. From a Visual Studio developer prompt initialized with
   vcvarsall.bat x64_arm 10.0.19041.0, run the build script with MSYS2 Bash.
   Pass the FFmpeg source, the patched libvpx source and the vpx.lib directory.
4. Set the WebmFfmpegRoot MSBuild property to the generated ffmpeg-arm/runtime
   directory when building the ARM app package. The runtime filenames match
   the existing FFmpeg imports.
