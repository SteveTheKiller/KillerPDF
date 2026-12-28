# KillerPDF 2.0.2 corpus report

Test date: 2026-12-25

The KillerPDF 2.0.2 candidate build saved 41,507 of the 46,944 inputs in the three normal collections, the same as 2.0.1 in the same session, and every input gave the same outcome as 2.0.1. It resaved the public regression set in 355.2 seconds against 353.6, inside 2.0.1's range of 321.6 to 367.3 seconds, and rendered three 300,000-line A0 CAD sheets in 11.7 seconds against 11.8. A separate gate tested all 80 damaged inputs and recorded 0 crashes and 0 timeouts, identical to 2.0.1 file for file. All 821 rendered images are pixel-identical to 2.0.1. Two peak memory medians landed just past 2.0.1's measured range in the first passes, and rechecks put both back inside it.

2.0.2 changes how the engine reads page trees, color functions, damaged black and white scans, Unicode tables that can't be read, and mesh gradients in page text. A few more unusual files could have saved or rendered, and none in this corpus did.

## Results

Counts are per pass, not the sum of repeated passes. Every pass of each build returned the same outcome for every input.

| Collection | Inputs | Saved | Skipped | Save failures | 2.0.2 median s | 2.0.2 range | 2.0.1 median s | 2.0.1 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Public regression | 16,696 | 15,478 | 1,069 | 149 | 355.181 | 353.146 to 410.507 | 353.575 | 321.649 to 367.284 |
| Standards and color | 649 | 399 | 230 | 20 | 8.604 | 8.380 to 8.625 | 8.044 | 8.007 to 8.743 |
| Private stress | 29,599 | 25,630 | 2,712 | 1,257 | 603.369 | One pass | 781.047 | One pass |
| Damaged-file safety | 80 | 0 | 78 | 2 | Separate timeout gate | | | |

Both builds ran slower than in the [2.0.1 report](../2.0.1/CORPUS.md), because the computer was less quiet. Compare these times with 2.0.1's measured here, not with older records. Stress ran once per build, 2.0.1 first, so its shorter time isn't evidence that 2.0.2 is faster.

Peak working set was 701.8 MB on regression against 701.6 MB, and 1,114.6 MB on stress against 1,127.3 MB. On standards the first passes gave 704.2 MB, 0.2 MB above the highest of 2.0.1's three passes, so it got three more passes of each build in alternating order: 706.0 MB (704.7 to 706.6) against 705.8 MB (704.0 to 706.6), inside the range ([standards-recheck.csv](standards-recheck.csv)).

## Rendering

Summed per-page render time, three measured passes per build in rotating order. The page sets are the same as in the [2.0.1 report](../2.0.1/CORPUS.md). Lines and Long are generated, not taken from the corpus.

| Set | Pages | Rendered | 2.0.2 median s | 2.0.2 range | 2.0.1 median s | 2.0.1 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Shared | 600 | 570 | 40.929 | 39.238 to 47.115 | 51.079 | 46.303 to 52.714 |
| Broad | 74 | 72 | 10.189 | 9.953 to 10.578 | 10.465 | 9.269 to 12.311 |
| Color | 175 | 175 | 20.513 | 20.389 to 21.330 | 20.703 | 20.633 to 21.291 |
| Lines | 3 | 3 | 11.736 | 10.536 to 12.087 | 11.802 | 11.578 to 12.286 |
| Long | 1 | 1 | 0.066 | 0.064 to 0.068 | 0.075 | 0.062 to 0.076 |

Every median for render time, open time and wall time is inside or below 2.0.1's range. Broad's peak memory, 329.1 MB, was 5.4 MB above it. Every render set therefore got five more passes of each build, alternating which went first, and Broad's peak memory came to 320.0 MB (311.9 to 336.8) against 322.4 MB (315.3 to 345.6). Median render time on the recheck, with the range:

| Set | 2.0.2 s | 2.0.1 s |
| --- | ---: | ---: |
| Shared | 37.393 (36.738 to 40.525) | 37.811 (36.911 to 39.110) |
| Broad | 9.420 (8.761 to 9.558) | 9.341 (8.950 to 9.429) |
| Color | 19.591 (17.610 to 20.861) | 18.846 (18.363 to 19.424) |
| Lines | 10.797 (10.444 to 10.952) | 11.248 (10.771 to 11.479) |
| Long | 0.063 (0.062 to 0.066) | 0.063 (0.062 to 0.065) |

Three medians that were inside 2.0.1's range in the first passes landed above it in the recheck: Color's render time by 0.167 s, Shared's summed open time by 0.093 s and Long's wall time by 0.022 s. Over all eight passes of each build, every 2.0.2 median for render time, open time, wall time and peak memory is inside 2.0.1's range. Across those eight passes Color takes 20.363 s against 19.258 s, about 6 percent more and inside 2.0.1's own spread of 18.363 to 21.291 s. [range-recheck.csv](range-recheck.csv) has every recheck pass.

Long is one 100,000-page document, and its measure is open time, the time from starting to read the file to having page 1 ready to render. The median open time was 0.892 s against 0.970 s in the first passes.

## Pixel changes

None. Shared, Broad, Color, Lines and Long were identical on all 821 images, and rendered counts were the same for both builds.

## Changes from the previous published record

Against 2.0.1, measured in the same session, no input changed outcome, no rendered page changed status, and no damaged input changed status. The saved, skipped and failed counts match the 2.0.1 report in every collection.

## Build and input identity

- Application: commit `dfaf09303e7e30265cdbb7a8c03ee3733b3aeb05` on `main`, untagged, file version `2.0.2.0`, built from `git archive` as a Release, framework-dependent, ReadyToRun publish with the codec and engine published the same way, the same flags as the 2.0.1 report. This is a candidate build, not the signed published binary.
- Tested executable SHA-256: `F3AD7388EE0F88EA0BECCEC3A8F0C30E98B6E5E8389323C2E8157745C704D408`.
- Baseline: tag `v2.0.1`, commit `c5ce01ee7f70c359ef527652435b54f48b5179b0`, executable SHA-256 `857E7E9FACE0169118ED4FAE7B3556FE7890799BE81A6C0FADA7D249BA56510C`.
- Inputs: the same 47,024 files by collection count as the 2.0.1 report, with the same Shared, Broad and Color render sets and the same generated Lines and Long files.

## Method and limits

The run used the Windows test PC with its AMD Ryzen 7 5700X (8 cores, 16 threads), 31.9 GiB RAM, Windows 11 Pro build 26300 and .NET 10.0.16. No builds or tests were started here during the measured passes, but other programs kept running, the host was not certified idle, and caches were not flushed.

Before any measurement, the rules for "worse" were written down: any input or page 2.0.1 handled that 2.0.2 does not, any damaged-file crash or timeout, any changed image, or a 2.0.2 median outside 2.0.1's range on the slow or heavy side, for time or for peak memory, which is then rechecked and investigated. 2.0.1 and 2.0.2 were measured together with no warmup. Regression, standards and the render sets received three measured passes per build, rotating the build order each pass; stress received one pass per build; each damaged input ran alone with a 30-second limit, once per build. The commands were `KillerPDF.App.exe --batch-resave` and `--batch-render` as in the 2.0.1 report.

This measures opening, resaving and rendering time and outcomes. It does not establish rendering fidelity, editing behavior or PDF standards compliance.

- [Summary by collection](benchmark-summary.csv)
- [Measured runs](benchmark-runs.csv)
- [Render summary](render-summary.csv) and [render runs](render-runs.csv)
- [Damaged-file outcomes](fuzz-summary.csv)
- [Render recheck](range-recheck.csv) and [standards recheck](standards-recheck.csv)
