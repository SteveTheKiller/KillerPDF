# KillerPDF 2.0.1 corpus report

Test date: 2026-12-20

The KillerPDF 2.0.1 candidate build saved 41,507 of the 46,944 inputs in the three normal collections, the same as 2.0.0 in the same session, and every input gave the same outcome as 2.0.0. It resaved the public regression set in 249.5 seconds against 229.5, inside 2.0.0's range of 217.3 to 297.6 seconds, and rendered three 300,000-line A0 CAD sheets in 9.8 seconds against 9.9. A separate gate tested all 80 damaged inputs and recorded 0 crashes and 0 timeouts, identical to 2.0.0 file for file. All 821 rendered images are pixel-identical to 2.0.0. Six medians landed past 2.0.0's measured range in the first passes, and rechecks with five more passes per build put all six back inside it.

2.0.1 is a bugfix release. Its engine changes are in text editing, text extraction and the reading of form buttons, which resaving and rendering do not use, so no change in outcome or image was expected, and none happened.

## Results

Counts are per pass, not the sum of repeated passes. Every pass of each build returned the same outcome for every input.

| Collection | Inputs | Saved | Skipped | Save failures | 2.0.1 median s | 2.0.1 range | 2.0.0 median s | 2.0.0 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Public regression | 16,696 | 15,478 | 1,069 | 149 | 249.488 | 220.225 to 253.670 | 229.539 | 217.294 to 297.608 |
| Standards and color | 649 | 399 | 230 | 20 | 6.713 | 6.480 to 6.963 | 7.159 | 6.947 to 10.135 |
| Private stress | 29,599 | 25,630 | 2,712 | 1,257 | 486.297 | One pass | 517.153 | One pass |
| Damaged-file safety | 80 | 0 | 78 | 2 | Separate timeout gate | | | |

Peak working set on standards was 703.2 MB against 703.9 MB, and stress, measured once per build, peaked at 1,117.1 MB against 1,116.8 MB. On regression the first passes gave 702.5 MB against 2.0.0's 700.1 MB, whose three passes landed on one value, so regression was rechecked with five more passes of each build in alternating order: 704.4 MB (704.2 to 704.7) against 704.3 MB (704.2 to 704.4), inside the range, with wall times of 246.798 s against 247.256 s and the same outcome for every input in all ten runs ([regression-recheck.csv](regression-recheck.csv)). The recheck stopped once during its sixth run, for a reason its log does not show; that run and the four after it were started again in the same order.

## Rendering

Summed per-page render time, three measured passes per build in rotating order. Shared, Broad and Color are the same page sets as the [2.0.0 report](../2.0.0/CORPUS.md). Lines and Long are generated, not taken from the corpus (see Build and input identity).

| Set | Pages | Rendered | 2.0.1 median s | 2.0.1 range | 2.0.0 median s | 2.0.0 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Shared | 600 | 570 | 34.303 | 34.067 to 35.465 | 34.887 | 33.673 to 36.304 |
| Broad | 74 | 72 | 8.583 | 8.372 to 8.765 | 8.833 | 8.728 to 8.847 |
| Color | 175 | 175 | 17.490 | 15.140 to 17.621 | 16.280 | 15.580 to 16.654 |
| Lines | 3 | 3 | 9.813 | 9.513 to 10.524 | 9.930 | 9.563 to 10.066 |
| Long | 1 | 1 | 0.066 | 0.065 to 0.069 | 0.062 | 0.060 to 0.065 |

Color render time, Color and Lines wall time, and Long render time and peak memory landed above 2.0.0's range in these passes. Every render set therefore got five more passes of each build, alternating which went first. Median render time, with the range:

| Set | 2.0.1 s | 2.0.0 s |
| --- | ---: | ---: |
| Shared | 34.746 (33.626 to 36.018) | 34.770 (33.535 to 36.846) |
| Broad | 8.177 (7.697 to 9.170) | 8.749 (7.671 to 9.207) |
| Color | 16.914 (16.667 to 17.498) | 17.020 (16.135 to 17.907) |
| Lines | 9.637 (9.493 to 10.002) | 9.606 (9.296 to 10.385) |
| Long | 0.063 (0.062 to 0.064) | 0.062 (0.061 to 0.064) |

On the recheck, every 2.0.1 median for render time, wall time and peak memory is inside 2.0.0's range. Color's wall time was 4.730 s against 4.791 s, Lines' 6.147 s against 6.143 s, and Long's peak memory 220.9 MB against 220.8 MB. The first figures were run-to-run spread: 2.0.0's own Color passes differ by up to 11 percent on render time. [range-recheck.csv](range-recheck.csv) has every recheck pass.

Lines is three A0 sheets of 300,000 short stroked lines each, rendered at 7020 by 4966 pixels: one plain, one under a triangle clip, and one with a save and restore around every stroke ([lines-per-sheet.csv](lines-per-sheet.csv) has each sheet's time). The batch renders the three sheets at once, so each sheet shares the processor with the other two and takes longer than it would alone.

Long is one 100,000-page document with a two-level page tree, and its measure is open time, the time from starting to read the file to having page 1 ready to render. The median open time was 0.898 s against 0.890 s, inside 2.0.0's range of 0.881 to 0.933 s. Shared's summed open time was 4.958 s against 5.238 s.

Render peak memory medians on the recheck were 413.2 MB on Shared against 418.6 MB, 325.2 MB on Broad against 325.5 MB, 500.3 MB on Color against 499.3 MB, 976.8 MB on Lines against 990.7 MB and 220.9 MB on Long against 220.8 MB. None is above 2.0.0's range.

## Pixel changes

None. Shared, Broad, Color, Lines and Long were identical on all 821 images, and rendered counts were the same for both builds.

## Changes from the previous published record

Against 2.0.0, measured in the same session, no input changed outcome, no rendered page changed status, and no damaged input changed status. 2.0.0 measured here is the same executable the [2.0.0 report](../2.0.0/CORPUS.md) tested, byte for byte, and its outcomes match that report's file for file, in all three collections. The OutcomeSHA256 values differ from that report's because the two runs sorted the rows differently before hashing; the per-file outcomes themselves were compared directly.

## Build and input identity

- Application: commit `2e51c5394d88abcb38901e7b98691d3f6f88323e` on `main`, untagged, file version `2.0.1.0`, built from `git archive` as a Release, framework-dependent, ReadyToRun publish with the codec and engine published the same way, the same flags as the 2.0.0 report. This is a candidate build, not the signed published binary. Later 2.0.1 commits change the Linux app and packages, the installer, the window code and command line checks, and some tests, and leave the engine's resave and render paths and these batch commands alone.
- Tested executable SHA-256: `857E7E9FACE0169118ED4FAE7B3556FE7890799BE81A6C0FADA7D249BA56510C`.
- Baseline: tag `v2.0.0`, commit `930c10d71dc482bb736a820b8c1d85f1a6cc1525`, executable SHA-256 `4E56AEAA8B737512228E964806044752F7293016FB86DFF32F2422EE4D7F5856`, identical to the executable the 2.0.0 report measured.
- Inputs: the same 47,024 files by collection count as the 2.0.0 report, with the same Shared, Broad and Color render sets and the same generated Lines and Long files.

## Method and limits

The run used the Windows test PC with its AMD Ryzen 7 5700X (8 cores, 16 threads), 31.9 GiB RAM, Windows 11 Pro build 26300 and .NET 10.0.16. Other work on the computer was paused for the measured passes, the host was not certified idle, and caches were not flushed.

Before any measurement, the rules for "worse" were written down: any input or page 2.0.0 handled that 2.0.1 does not, any damaged-file crash or timeout, any changed image, or a 2.0.1 median outside 2.0.0's range on the slow or heavy side, for time or for peak memory, which is then rechecked and investigated. 2.0.0 and 2.0.1 were measured together with no warmup. Regression, standards and the render sets received three measured passes per build, rotating the build order each pass; stress received one pass per build; each damaged input ran alone with a 30-second limit, once per build. The six medians past 2.0.0's range were then rechecked with five more passes of each build in alternating order, kept apart in the recheck CSVs. The commands were `KillerPDF.App.exe --batch-resave` and `--batch-render` as in the 2.0.0 report; Lines rendered page 1 at 7020 pixels and Long page 1 at 1024 pixels.

This measures opening, resaving and rendering time and outcomes. It does not establish rendering fidelity, editing behavior or PDF standards compliance.

- [Summary by collection](benchmark-summary.csv)
- [Measured runs](benchmark-runs.csv)
- [Render summary](render-summary.csv) and [render runs](render-runs.csv)
- [Damaged-file outcomes](fuzz-summary.csv)
- [Render recheck](range-recheck.csv), [regression recheck](regression-recheck.csv) and [Lines per sheet](lines-per-sheet.csv)
