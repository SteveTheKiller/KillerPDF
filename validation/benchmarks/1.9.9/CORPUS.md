# KillerPDF 1.9.9 corpus report

Test date: 2026-12-05

The KillerPDF 1.9.9 candidate build saved 41,505 of the 46,944 inputs in the three normal collections, with every input giving exactly the same outcome as 1.9.8 in the same session. A separate gate tested all 80 damaged inputs and recorded 0 crashes and 0 timeouts, identical to 1.9.8 file for file. All 817 rendered images are pixel-identical to 1.9.8. Two medians landed just past 1.9.8's measured range in the first passes; the recheck put Broad render time back inside it, and left regression peak memory 0.2 MB higher, which the larger application and engine files account for.

## Results

Counts are per pass, not the sum of repeated passes. Every pass returned the same outcome for every input, and the same outcome as 1.9.8.

| Collection | Inputs | Saved | Skipped | Save failures | 1.9.9 median s | 1.9.9 range | 1.9.8 median s | 1.9.8 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Public regression | 16,696 | 15,478 | 1,069 | 149 | 183.151 | 182.685 to 185.614 | 181.500 | 181.458 to 230.856 |
| Standards and color | 649 | 399 | 230 | 20 | 5.716 | 5.656 to 6.159 | 6.240 | 5.686 to 10.078 |
| Private stress | 29,599 | 25,628 | 2,712 | 1,259 | 455.618 | One pass | 478.517 | One pass |
| Damaged-file safety | 80 | 0 | 78 | 2 | Separate timeout gate | | | |

Peak working set on standards was 702.9 to 705.4 MB against 1.9.8's 703.7 to 708.2 MB, and stress, measured once per build, peaked at 1,132.6 MB against 1,170.6 MB. On regression, 1.9.9 peaked at 704.0 to 704.1 MB against 703.8 to 703.9 MB, a median 0.1 MB above 1.9.8's highest pass. Two more alternating regression passes per build repeated it, 703.1 and 703.2 MB against 702.8 and 703.0 MB. The 1.9.9 application and engine files are 0.45 MB larger than 1.9.8's, and loading that code accounts for the difference. [range-recheck.csv](range-recheck.csv) has every recheck pass.

## Rendering

Summed per-page render time for the same three page sets as the [1.9.8 report](../1.9.8/CORPUS.md), three measured passes per build in rotating order:

| Set | Pages | Rendered | 1.9.9 median s | 1.9.9 range | 1.9.8 median s | 1.9.8 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Shared | 600 | 570 | 29.752 | 29.142 to 31.114 | 29.697 | 28.879 to 29.858 |
| Broad | 74 | 72 | 8.343 | 8.158 to 8.499 | 8.147 | 7.588 to 8.299 |
| Color | 175 | 175 | 14.001 | 13.609 to 14.949 | 15.657 | 14.491 to 15.744 |

Broad's 1.9.9 median was 44 ms past 1.9.8's slowest pass, while its wall time was lower than 1.9.8's. Five more alternating Broad passes per build gave 1.9.9 a median of 8.158 s against 1.9.8's 8.364 s, inside 1.9.8's range of 7.433 to 9.690 s, so the first figure was run-to-run spread. [range-recheck.csv](range-recheck.csv) has every pass.

Render peak memory medians were 537.9 MB on Shared against 1.9.8's 552.8 MB (range 415.5 to 581.4), 326.0 MB on Broad against 322.8 MB (range 322.4 to 329.5), and 467.5 MB on Color against 504.9 MB. All three are inside 1.9.8's range or below it. Both builds ran faster in this session than in the 1.9.8 report. The 1.9.8 executable is byte-identical to the one that report measured, so the difference is the session, not the build.

## Pixel changes

None. Shared, Broad and Color were identical on all 817 images. The criteria written before the run allowed two engine rendering changes since `v1.9.8`: DynaLab stroke fonts now run their own TrueType instructions, and a thin outline over a letter's own fill in another color keeps its true width. Neither changed any page in these sets.

## Changes from the previous published record

Against 1.9.8, measured in the same session, no input changed outcome in any collection, and no damaged input changed status. [outcome-transitions.csv](outcome-transitions.csv) is empty for that reason.

## Build and input identity

- Application: commit `45b9a6f85d500d9cc7944fb63b683b569cf9b8d5` on `main`, untagged, file version `1.9.9.0`, built from `git archive` as a Release, framework-dependent, ReadyToRun publish with the codec and engine published the same way, the same flags as the 1.9.8 report. This is a candidate build, not the signed published binary.
- Tested executable SHA-256: `F4D055FD54CDC5E25F76A07B67B79AD43EFDAFC48D6F9143A5E8E5C478A24A75`.
- Baseline: tag `v1.9.8`, commit `d9ae085f44ed0614e14c8e9ddea4550da505baca`, executable SHA-256 `FF72AA299580921671FFDA0AAAB6EA09E0CF2A0C3BE470EC813327C27A07C654`, the same executable hash as the 1.9.8 report.
- Inputs: the same 47,024 files by collection count as the 1.9.8 report. The render sets were copied from the corpus and matched by SHA-256, with 0 mismatches.

## Method and limits

The run used the Windows test PC with its AMD Ryzen 7 5700X (8 cores, 16 threads), 31.9 GiB RAM, Windows 11 Pro build 26300 and .NET 10.0.15. The host was not certified idle, and caches were not flushed.

Before any measurement, the rules for "worse" were written down: any input or page 1.9.8 handled that 1.9.9 does not, any damaged-file crash or timeout, or a 1.9.9 median outside 1.9.8's range on the slow or heavy side, for time or for peak memory, which is then investigated. 1.9.8 and 1.9.9 were measured together with no warmup. Regression, standards and the render sets received three measured passes per build, rotating the build order each pass; stress received one pass per build; each damaged input ran alone with a 30-second limit, once per build. The two range flags were rechecked afterward with extra alternating passes, kept apart in the recheck CSV. The commands were `KillerPDF.App.exe --batch-resave` and `--batch-render` as in the 1.9.8 report. The CSVs carry both builds' passes from this session, marked by version, because the 1.9.8 figures above are this session's baseline rather than the 1.9.8 report's.

This measures opening, resaving and rendering time and outcomes. It does not establish rendering fidelity, editing behavior or PDF standards compliance.

- [Summary by collection](benchmark-summary.csv)
- [Measured runs](benchmark-runs.csv)
- [Render summary](render-summary.csv) and [render runs](render-runs.csv)
- [Range recheck](range-recheck.csv)
- [Damaged-file status summary](fuzz-summary.csv)
- [Outcome transitions from 1.9.8](outcome-transitions.csv)
