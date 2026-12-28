# Tesseract

The Android and Linux apps read scanned pages with Tesseract, called through its C interface
(`Linux/Compat/Tesseract.cs`). Upstream has no Android build and the distributions' own differ by
version, so all three libraries are built from the release sources. Each `libtesseract.so` is one
library with Leptonica and the C++ runtime linked in. Windows uses the Tesseract NuGet package
instead.

| Source | Archive SHA-256 |
|---|---|
| [Tesseract 5.5.5](https://github.com/tesseract-ocr/tesseract/archive/refs/tags/5.5.5.tar.gz) | `B02CF6F37CFC95BE5BF7E4B2D39E51997B1AC41F7BEB4E2BD16777BB67561C79` |
| [Leptonica 1.87.0](https://github.com/DanBloomberg/leptonica/releases/download/1.87.0/leptonica-1.87.0.tar.gz) | `C73363397F96EB1295602BF44D708A994AD42046C791BF03EA0505D829BDB6A7` |

- Licenses: Tesseract is Apache-2.0 (`LICENSE-tesseract.txt`), Leptonica is BSD-2-Clause
  (`LICENSE-leptonica.txt`). Both texts are from the release archives.
- Toolchain: NDK 29.0.14206865 and CMake 4.1.2 with Ninja, for `arm64-v8a` and `x86_64`.

## Android

Both builds share `-G Ninja -DCMAKE_TOOLCHAIN_FILE=<ndk>/build/cmake/android.toolchain.cmake
-DANDROID_PLATFORM=android-29 -DANDROID_STL=c++_static -DCMAKE_BUILD_TYPE=Release
-DCMAKE_POSITION_INDEPENDENT_CODE=ON "-DCMAKE_C_FLAGS=-ffile-prefix-map=<work>=."
"-DCMAKE_CXX_FLAGS=-ffile-prefix-map=<work>=."`. `<work>` is the full path, with forward slashes, of
the folder that holds the sources and the build folders. Without the last two options, Tesseract's
error messages name the folder it was built in, 72 times in each library.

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
| `android-arm64/libtesseract.so` | `arm64-v8a` | 5,465,952 | `115EF787B7A26923E51D8EC4B1EF8A82EAE2C7004A2E0A570564BEC60635432F` |
| `android-x64/libtesseract.so` | `x86_64` | 5,673,112 | `D0E60A7D33904D6772884745DCC8EBCD02AC0086A706C2ECB624A42509084192` |

Versions 2.0.0 and 2.0.1 had the same libraries built without the `-ffile-prefix-map` options. Built
that way again, they came out the same except for the build ID, 20 bytes. With the options the
exported symbols, sections and alignment are the same, and both libraries read seven sample pages to
the same text, confidence and word boxes. Two different work folders gave the same files.

## Linux

The Linux library has to load on the oldest system the packages support, Ubuntu 22.04 with
glibc 2.35, so it is built there: a WSL `Ubuntu-22.04` used only for this, with
`apt-get install build-essential cmake ninja-build` (GCC 11.4.0, CMake 3.22.1, Ninja 1.10.1). The
deb package's own check refuses any bundled library that needs a newer glibc.

Check both archives against the hashes above first, then, from the folder they were unpacked in:

```bash
cmake -S leptonica-1.87.0 -B build-leptonica -G Ninja -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_POSITION_INDEPENDENT_CODE=ON -DBUILD_SHARED_LIBS=OFF -DBUILD_PROG=OFF -DSW_BUILD=OFF \
  -DENABLE_ZLIB=OFF -DENABLE_PNG=OFF -DENABLE_GIF=OFF -DENABLE_JPEG=OFF -DENABLE_TIFF=OFF \
  -DENABLE_WEBP=OFF -DENABLE_OPENJPEG=OFF -DCMAKE_INSTALL_PREFIX="$PWD/leptonica-prefix"
cmake --build build-leptonica && cmake --install build-leptonica
cmake -S tesseract-5.5.5 -B build-tesseract -G Ninja -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_POSITION_INDEPENDENT_CODE=ON -DBUILD_SHARED_LIBS=ON -DBUILD_TRAINING_TOOLS=OFF \
  -DBUILD_TESTS=OFF -DGRAPHICS_DISABLED=ON -DDISABLED_LEGACY_ENGINE=ON -DDISABLE_TIFF=ON \
  -DLEPT_TIFF_RESULT=1 -DDISABLE_ARCHIVE=ON -DDISABLE_CURL=ON -DOPENMP_BUILD=OFF -DSW_BUILD=OFF \
  -DENABLE_CCACHE=OFF -DENABLE_PRECOMPILED_HEADERS=OFF -DINSTALL_CONFIGS=OFF \
  -DLeptonica_DIR="$PWD/leptonica-prefix/lib/cmake/leptonica" \
  -DCMAKE_CXX_FLAGS=-DTESSERACT_IMAGEDATA_AS_PIX \
  "-DCMAKE_SHARED_LINKER_FLAGS=-static-libstdc++ -static-libgcc -Wl,--exclude-libs,ALL"
cmake --build build-tesseract --target libtesseract
cp build-tesseract/libtesseract.so.5.5.5 libtesseract.so
strip --strip-unneeded libtesseract.so
```

- Leptonica and Tesseract take the same options as on Android, without the NDK's.
- `-static-libstdc++ -static-libgcc` link the C++ runtime in, as `c++_static` does on Android, and
  `--exclude-libs,ALL` keeps its symbols and Leptonica's private, so only Tesseract's C interface
  is exported.
- `TESSERACT_IMAGEDATA_AS_PIX` keeps each text line as a picture in memory. Without it, Tesseract
  encodes every line as a PNG, which this Leptonica cannot do, and prints a warning before it falls
  back to another format.

The library needs only `libc` and `libm`, its newest glibc symbol is `GLIBC_2.34`, and its soname
is `libtesseract.so.5.5`; the app loads it by path, so the name does not matter. All twenty C functions the binding imports are exported. The Linux csproj
copies it beside the app, where `Linux/Compat/Tesseract.cs` looks first, and `build/build-appimage.ps1`
puts both license texts in `usr/share/doc/killerpdf`, from where every package takes them.

| File | ABI | Size | Library SHA-256 |
|---|---|---|---|
| `linux-x64/libtesseract.so` | `x86_64` | 6,068,664 | `D4B99102066F0BEE6B48013E63DB4B1937675F51D9B66F7F215242A8BC7F0A15` |
