# KillerPDF 1.9.10 corpus report

Test date: 2026-12-08

The KillerPDF 1.9.10 candidate build saved 41,505 of the 46,944 inputs in the three normal collections, with every input giving exactly the same outcome as 1.9.9 in the same session. A separate gate tested all 80 damaged inputs and recorded 0 crashes and 0 timeouts, identical to 1.9.9 file for file. All 817 rendered images are pixel-identical to 1.9.9. Four medians landed past 1.9.9's measured range in the first passes. The rechecks put Color render time, Shared render memory and stress memory back inside or below 1.9.9, and left standards peak memory 0.6 MB higher, which the larger application and engine files account for.

## Results

Counts are per pass, not the sum of repeated passes. Every pass returned the same outcome for every input, and the same outcome as 1.9.9.

| Collection | Inputs | Saved | Skipped | Save failures | 1.9.10 median s | 1.9.10 range | 1.9.9 median s | 1.9.9 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Public regression | 16,696 | 15,478 | 1,069 | 149 | 235.784 | 230.070 to 236.689 | 231.482 | 229.934 to 271.152 |
| Standards and color | 649 | 399 | 230 | 20 | 6.883 | 6.790 to 7.484 | 6.385 | 6.371 to 10.172 |
| Private stress | 29,599 | 25,628 | 2,712 | 1,259 | 547.840 | One pass | 565.875 | One pass |
| Damaged-file safety | 80 | 0 | 78 | 2 | Separate timeout gate | | | |

Peak working set on regression was 704.2 to 704.6 MB against 1.9.9's 703.7 to 704.6 MB. On standards, 1.9.10 peaked at 704.3 to 704.6 MB against 702.0 to 703.9 MB, a median 0.4 MB above 1.9.9's highest pass. Five more alternating standards passes per build gave 1.9.10 a median of 704.4 MB (703.9 to 708.1) against 1.9.9's 703.8 MB (702.7 to 704.4). The 1.9.10 application and engine files are 1.6 MB larger than 1.9.9's, mostly the strings for six new languages, and loading that code accounts for the difference.

Stress, measured once per build, peaked at 1,164.7 MB against 1,143.9 MB in the first pass. One more pass per build reversed it, 1,120.2 MB against 1,152.4 MB, so the first figure was run-to-run spread. [range-recheck.csv](range-recheck.csv) has every recheck pass.

## Rendering

Summed per-page render time for the same three page sets as the [1.9.9 report](../1.9.9/CORPUS.md), three measured passes per build in rotating order:

| Set | Pages | Rendered | 1.9.10 median s | 1.9.10 range | 1.9.9 median s | 1.9.9 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Shared | 600 | 570 | 39.983 | 39.606 to 40.346 | 40.056 | 37.132 to 41.007 |
| Broad | 74 | 72 | 11.536 | 11.198 to 11.909 | 11.586 | 11.497 to 11.822 |
| Color | 175 | 175 | 21.477 | 19.747 to 21.982 | 20.665 | 20.637 to 20.912 |

Color's 1.9.10 median was 565 ms past 1.9.9's slowest pass. Five more alternating Color passes per build gave 1.9.10 a median of 20.418 s against 1.9.9's 20.894 s, inside 1.9.9's range of 19.430 to 25.494 s, so the first figure was run-to-run spread.

Render peak memory medians were 317.2 MB on Broad against 1.9.9's 330.8 MB, and 480.3 MB on Color against 494.4 MB. Shared's first median was 552.4 MB against 524.4 MB (range 409.3 to 533.4). Five more alternating Shared passes per build gave 1.9.10 a median of 540.0 MB (472.0 to 553.2) against 1.9.9's 553.5 MB (542.8 to 575.7), so that one was spread as well. [range-recheck.csv](range-recheck.csv) has every pass.

Both builds ran slower in this session than in the 1.9.9 report. The 1.9.9 executable is byte-identical to the one that report measured, so the difference is the session, not the build.

## Pixel changes

None. Shared, Broad and Color were identical on all 817 images. The criteria written before the run allowed one engine rendering change since `v1.9.9`: a tiling pattern with more cells over its whole fill area than the limit now draws only the cells under the painted area instead of refusing the page. Rendered counts were the same for both builds, so no page in these sets changed because of it.

## Changes from the previous published record

Against 1.9.9, measured in the same session, no input changed outcome in any collection, and no damaged input changed status. [outcome-transitions.csv](outcome-transitions.csv) is empty for that reason.

## Build and input identity

- Application: commit `a814208fab9dabad42faec8383452c9a66009304` on `main`, untagged, file version `1.9.10.0`, built from `git archive` as a Release, framework-dependent, ReadyToRun publish with the codec and engine published the same way, the same flags as the 1.9.9 report. This is a candidate build, not the signed published binary. The one later commit before the report changes only a toolbar tile's icon, which resaving and rendering do not use.
- Tested executable SHA-256: `40D0281DCD59122C90F76FFEEC5422C117289EBC75AECA2C6FC854DC6BA7F5FF`.
- Baseline: tag `v1.9.9`, commit `919ca0d71223b1cc9955346294a5017d66d37b10`, executable SHA-256 `F4D055FD54CDC5E25F76A07B67B79AD43EFDAFC48D6F9143A5E8E5C478A24A75`, the same executable hash as the 1.9.9 report.
- Inputs: the same 47,024 files by collection count as the 1.9.9 report. The render sets were copied from the corpus and matched by SHA-256, with 0 mismatches.

## Method and limits

The run used the Windows test PC with its AMD Ryzen 7 5700X (8 cores, 16 threads), 31.9 GiB RAM, Windows 11 Pro build 26300 and .NET 10.0.15. The host was not certified idle, and caches were not flushed.

Before any measurement, the rules for "worse" were written down: any input or page 1.9.9 handled that 1.9.10 does not, any damaged-file crash or timeout, or a 1.9.10 median outside 1.9.9's range on the slow or heavy side, for time or for peak memory, which is then investigated. 1.9.9 and 1.9.10 were measured together with no warmup. Regression, standards and the render sets received three measured passes per build, rotating the build order each pass; stress received one pass per build; each damaged input ran alone with a 30-second limit, once per build. The four range flags were rechecked afterward with extra alternating passes, kept apart in the recheck CSV. The commands were `KillerPDF.App.exe --batch-resave` and `--batch-render` as in the 1.9.9 report. The CSVs carry both builds' passes from this session, marked by version, because the 1.9.9 figures above are this session's baseline rather than the 1.9.9 report's.

This measures opening, resaving and rendering time and outcomes. It does not establish rendering fidelity, editing behavior or PDF standards compliance.

- [Summary by collection](benchmark-summary.csv)
- [Measured runs](benchmark-runs.csv)
- [Render summary](render-summary.csv) and [render runs](render-runs.csv)
- [Range recheck](range-recheck.csv)
- [Damaged-file status summary](fuzz-summary.csv)
- [Outcome transitions from 1.9.9](outcome-transitions.csv)
