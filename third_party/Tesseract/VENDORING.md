# Tesseract

The Android app reads scanned pages with Tesseract, called through its C interface
(`Linux/Compat/Tesseract.cs`). Upstream has no Android build, so both libraries are built from the
release sources. Each `libtesseract.so` is one library with Leptonica and the C++ runtime linked in.
Neither ships in the Windows or Linux app: Windows uses the Tesseract NuGet package and Linux the
distribution's own library.

| Source | Archive SHA-256 |
|---|---|
| [Tesseract 5.5.5](https://github.com/tesseract-ocr/tesseract/archive/refs/tags/5.5.5.tar.gz) | `B02CF6F37CFC95BE5BF7E4B2D39E51997B1AC41F7BEB4E2BD16777BB67561C79` |
| [Leptonica 1.87.0](https://github.com/DanBloomberg/leptonica/releases/download/1.87.0/leptonica-1.87.0.tar.gz) | `C73363397F96EB1295602BF44D708A994AD42046C791BF03EA0505D829BDB6A7` |

- Licenses: Tesseract is Apache-2.0 (`LICENSE-tesseract.txt`), Leptonica is BSD-2-Clause
  (`LICENSE-leptonica.txt`). Both texts are from the release archives.
- Toolchain: NDK 29.0.14206865 and CMake 4.1.2 with Ninja, for `arm64-v8a` and `x86_64`.

Both builds share `-G Ninja -DCMAKE_TOOLCHAIN_FILE=<ndk>/build/cmake/android.toolchain.cmake
-DANDROID_PLATFORM=android-29 -DANDROID_STL=c++_static -DCMAKE_BUILD_TYPE=Release
-DCMAKE_POSITION_INDEPENDENT_CODE=ON`.

Leptonica is built as a static library without any picture formats, since pages reach Tesseract as
raw gray pixels: `-DBUILD_SHARED_LIBS=OFF -DBUILD_PROG=OFF -DSW_BUILD=OFF -DENABLE_ZLIB=OFF
-DENABLE_PNG=OFF -DENABLE_GIF=OFF -DENABLE_JPEG=OFF -DENABLE_TIFF=OFF -DENABLE_WEBP=OFF
-DENABLE_OPENJPEG=OFF`, then installed into a prefix for Tesseract to find.

Tesseract's `libtesseract` target is built with `-DBUILD_SHARED_LIBS=ON -DBUILD_TRAINING_TOOLS=OFF
-DBUILD_TESTS=OFF -DGRAPHICS_DISABLED=ON -DDISABLED_LEGACY_ENGINE=ON -DDISABLE_TIFF=ON
-DLEPT_TIFF_RESULT=1 -DDISABLE_ARCHIVE=ON -DDISABLE_CURL=ON -DOPENMP_BUILD=OFF -DSW_BUILD=OFF
-DENABLE_CCACHE=OFF -DENABLE_PRECOMPILED_HEADERS=OFF -DINSTALL_CONFIGS=OFF
-DCMAKE_SHARED_LINKER_FLAGS=-Wl,-z,max-page-size=16384`, with `Leptonica_DIR` set to that prefix.

- The legacy engine is left out: the app downloads only the LSTM models (tessdata_fast and
  tessdata_best).
- `LEPT_TIFF_RESULT=1` answers a check that CMake would otherwise have to run on the phone: this
  Leptonica has no TIFF.
- On Android, Tesseract's CMake asks for Google's cpu_features only to find NEON on 32-bit ARM
  (`src/arch/simddetect.cpp`). arm64 always has NEON and x86_64 uses cpuid, so
  `CpuFeaturesNdkCompat_DIR` points at a stand-in package whose `CpuFeatures::ndk_compat` target is
  empty: `add_library(CpuFeatures::ndk_compat INTERFACE IMPORTED)`.

Each library is then stripped with the NDK's `llvm-strip --strip-unneeded`. Each needs only `libc`,
`libm` and `libdl`, has the soname `libtesseract.so`, and loads with 16 KB pages (every LOAD segment
is aligned to `0x4000`). All twenty C functions the binding imports are exported.

| File | ABI | Size | Library SHA-256 |
|---|---|---|---|
| `android-arm64/libtesseract.so` | `arm64-v8a` | 5,468,768 | `CE20E3A604CA5D2B4AF02BF68BD188F313E0C1DF877B06FE0D5E53411FA3DCA0` |
| `android-x64/libtesseract.so` | `x86_64` | 5,675,928 | `86DFC0CEE05843963138AEE21A08435AA6166918469F2A545DA8B2CFE0650D65` |
