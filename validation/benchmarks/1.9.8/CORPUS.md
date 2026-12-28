# KillerPDF 1.9.8 corpus report

Test date: 2026-11-27

The KillerPDF 1.9.8 candidate build saved 41,505 of the 46,944 inputs in the three normal collections, with every input giving exactly the same outcome as 1.9.7 in the same session. A separate gate tested all 80 damaged inputs and recorded 0 crashes and 0 timeouts, identical to 1.9.7 file for file. All 817 rendered images are pixel-identical to 1.9.7, as expected, because the engine changed only its version number and changelog. Every opening, saving and rendering median, for time and for peak memory, is inside 1.9.7's measured range or below it.

## Results

Counts are per pass, not the sum of repeated passes. Every pass returned the same outcome for every input, and the same outcome as 1.9.7.

| Collection | Inputs | Saved | Skipped | Save failures | 1.9.8 median s | 1.9.8 range | 1.9.7 median s | 1.9.7 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Public regression | 16,696 | 15,478 | 1,069 | 149 | 237.097 | 233.572 to 237.534 | 235.795 | 234.830 to 259.504 |
| Standards and color | 649 | 399 | 230 | 20 | 6.735 | 6.103 to 6.858 | 6.439 | 5.987 to 6.996 |
| Private stress | 29,599 | 25,628 | 2,712 | 1,259 | 487.642 | One pass | 523.122 | One pass |
| Damaged-file safety | 80 | 0 | 78 | 2 | Separate timeout gate | | | |

Peak working set on regression was 703.2 to 703.5 MB against 1.9.7's 703.1 to 704.1 MB, and on standards 703.0 to 706.1 MB against 703.9 to 708.8 MB, a median of 703.9 MB against 704.7 MB. Stress, measured once per build, peaked at 1,119.5 MB against 1,118.7 MB.

## Rendering

Summed per-page render time for the same three page sets as the [1.9.7 report](../1.9.7/CORPUS.md), three measured passes per build in rotating order:

| Set | Pages | Rendered | 1.9.8 median s | 1.9.8 range | 1.9.7 median s | 1.9.7 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Shared | 600 | 570 | 35.359 | 34.348 to 38.246 | 33.965 | 32.289 to 36.037 |
| Broad | 74 | 72 | 9.463 | 8.917 to 10.290 | 9.250 | 9.207 to 9.602 |
| Color | 175 | 175 | 17.656 | 16.924 to 19.229 | 17.552 | 17.114 to 19.530 |

Render peak memory medians were 546.4 MB on Shared against 1.9.7's 519.1 MB (range 403.9 to 554.5), 330.3 MB on Broad against 340.9 MB, and 495.3 MB on Color against 504.3 MB. All three are inside 1.9.7's range, so no recheck was needed. Both builds rendered more slowly in this session than in the 1.9.7 report. The 1.9.7 executable is byte-identical to the one that report measured, so the difference is the session, not the build.

## Pixel changes

None. Shared, Broad and Color were identical on all 817 images, which matches the criteria written before the run: between `v1.9.7` and the candidate, the engine changed only its version number and changelog.

## Changes from the previous published record

Against 1.9.7, measured in the same session, no input changed outcome in any collection, and no damaged input changed status. [outcome-transitions.csv](outcome-transitions.csv) is empty for that reason.

## Build and input identity

- Application: commit `e9a1eb790f641e9433d117020a7f5831688f719f` on `main`, untagged, file version `1.9.8.0`, built from `git archive` as a Release, framework-dependent, ReadyToRun publish with the codec and engine published the same way, the same flags as the 1.9.7 report. This is a candidate build, not the signed published binary.
- Tested executable SHA-256: `FF72AA299580921671FFDA0AAAB6EA09E0CF2A0C3BE470EC813327C27A07C654`.
- Baseline: tag `v1.9.7`, commit `31c486519a6588c086af192b0853966b34b38f39`, executable SHA-256 `755CBD75FEEA0904F8C03D712A951A27EC77E713D568793FF6CE8EB9E148579C`, the same executable hash as the 1.9.7 report.
- Inputs: the same 47,024 files by collection count as the 1.9.7 report. The render sets were copied from the corpus and matched by SHA-256, with 0 mismatches.

## Method and limits

The run used the Windows test PC with its AMD Ryzen 7 5700X (8 cores, 16 threads), 31.9 GiB RAM, Windows 11 Pro build 26300 and .NET 10.0.15. The host was not certified idle, and caches were not flushed.

Before any measurement, the rules for "worse" were written down: any input or page 1.9.7 handled that 1.9.8 does not, any damaged-file crash or timeout, or a 1.9.8 median outside 1.9.7's range on the slow or heavy side, for time or for peak memory. 1.9.7 and 1.9.8 were measured together with no warmup. Regression, standards and the render sets received three measured passes per build, rotating the build order each pass; stress received one pass per build; each damaged input ran alone with a 30-second limit, once per build. The commands were `KillerPDF.App.exe --batch-resave` and `--batch-render` as in the 1.9.7 report. The CSVs carry both builds' passes from this session, marked by version, because the 1.9.7 figures above are this session's baseline rather than the 1.9.7 report's.

This measures opening, resaving and rendering time and outcomes. It does not establish rendering fidelity, editing behavior or PDF standards compliance.

- [Summary by collection](benchmark-summary.csv)
- [Measured runs](benchmark-runs.csv)
- [Render summary](render-summary.csv) and [render runs](render-runs.csv)
- [Damaged-file status summary](fuzz-summary.csv)
- [Outcome transitions from 1.9.7](outcome-transitions.csv)
