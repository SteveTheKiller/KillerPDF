# KillerPDF 2.0.0 corpus report

Test date: 2026-12-19

The KillerPDF 2.0.0 candidate build saved 41,507 of the 46,944 inputs in the three normal collections, two more than 1.9.11 in the same session, and no input 1.9.11 saved failed. It resaved the public regression set in 269.8 seconds against 290.6 and rendered three 300,000-line A0 CAD sheets in 10.2 seconds against 9.7, inside 1.9.11's range. A separate gate tested all 80 damaged inputs and recorded 0 crashes and 0 timeouts, identical to 1.9.11 file for file. All 821 rendered images are pixel-identical to 1.9.11. Four medians landed past 1.9.11's measured range in the first passes, and a recheck with six passes per build put all four back inside it.

This run replaces one from December 18 on an earlier candidate, `a7ed94b`, because three text editing changes reached the engine after it. Both runs agree on every input's outcome, every rendered image and every damaged file. `a7ed94b` was itself a correction: the candidate before it, `0d7d2bf`, rendered Shared, Broad and Color 5 to 8 percent above 1.9.11's range, because the font Unicode table recovery added for issue 572 searched every table for keywords run together. It now searches only when a keyword touches its neighbor.

## Results

Counts are per pass, not the sum of repeated passes. Every pass of each build returned the same outcome for every input.

| Collection | Inputs | Saved | Skipped | Save failures | 2.0.0 median s | 2.0.0 range | 1.9.11 median s | 1.9.11 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Public regression | 16,696 | 15,478 | 1,069 | 149 | 269.797 | 224.020 to 278.421 | 290.570 | 233.135 to 299.570 |
| Standards and color | 649 | 399 | 230 | 20 | 6.640 | 6.315 to 6.920 | 7.387 | 6.457 to 11.711 |
| Private stress | 29,599 | 25,630 | 2,712 | 1,257 | 519.222 | One pass | 544.584 | One pass |
| Damaged-file safety | 80 | 0 | 78 | 2 | Separate timeout gate | | | |

Peak working set on regression was 701.4 to 701.8 MB against 1.9.11's 701.8 to 704.1 MB, and on standards 705.1 to 707.9 MB against 706.3 to 706.8 MB, with medians of 707.6 against 706.6. That standards median is 0.8 MB past 1.9.11's range, so standards was rechecked too: 704.4 MB (702.7 to 705.7) against 702.3 MB (701.3 to 706.6), inside the range ([standards-recheck.csv](standards-recheck.csv)). Stress, measured once per build, peaked at 1,112.3 MB against 1,136.2 MB.

## Rendering

Summed per-page render time, three measured passes per build in rotating order. Shared, Broad and Color are the same page sets as the [1.9.11 report](../1.9.11/CORPUS.md). Lines and Long are generated, not taken from the corpus (see Build and input identity).

| Set | Pages | Rendered | 2.0.0 median s | 2.0.0 range | 1.9.11 median s | 1.9.11 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Shared | 600 | 570 | 34.941 | 34.571 to 35.461 | 33.957 | 32.328 to 33.969 |
| Broad | 74 | 72 | 8.005 | 7.815 to 9.041 | 9.225 | 8.614 to 9.246 |
| Color | 175 | 175 | 17.807 | 17.664 to 19.156 | 16.780 | 16.383 to 17.742 |
| Lines | 3 | 3 | 10.231 | 9.992 to 10.484 | 9.742 | 9.401 to 10.362 |
| Long | 1 | 1 | 0.064 | 0.062 to 0.064 | 0.064 | 0.063 to 0.067 |

Shared and Color render time and Color peak memory landed above 1.9.11's range in these passes. Color was also more than 5 percent slower, which by the rules below calls for the earlier candidate in the same session. Every render set therefore got six more passes of each of the three builds, with each build going first, second and last twice. Median render time, with the range:

| Set | 2.0.0 s | 1.9.11 s | Earlier candidate `a7ed94b` s |
| --- | ---: | ---: | ---: |
| Shared | 35.239 (34.387 to 38.773) | 35.257 (33.952 to 38.052) | 35.781 (34.872 to 39.129) |
| Broad | 8.685 (7.808 to 9.766) | 8.769 (7.684 to 9.067) | 9.089 (8.668 to 9.500) |
| Color | 16.715 (15.934 to 18.902) | 17.751 (16.543 to 18.839) | 18.082 (16.657 to 18.950) |
| Lines | 10.161 (9.455 to 11.245) | 10.534 (10.199 to 10.968) | 10.390 (9.678 to 10.911) |
| Long | 0.064 (0.060 to 0.066) | 0.064 (0.060 to 0.065) | 0.065 (0.064 to 0.068) |

Color's peak memory was 481.6 MB (474.3 to 519.4) against 495.9 MB (480.9 to 516.7). One build's own passes differ by up to 19 percent on Color, more than the 6 percent it first seemed to lose, and the order reversed with more passes. The first figures were run-to-run spread, not a slower renderer. [range-recheck.csv](range-recheck.csv) has every recheck pass.

Lines is three A0 sheets of 300,000 short stroked lines each, rendered at 7020 by 4966 pixels: one plain, one under a triangle clip, and one with a save and restore around every stroke. In the six recheck passes per build, the per-sheet medians were 3.175 s against 3.332 s plain, 3.415 s against 3.509 s clipped, and 3.569 s against 3.704 s with save and restore ([lines-per-sheet.csv](lines-per-sheet.csv)). The batch renders the three sheets at once, so each sheet shares the processor with the other two and takes longer than it would alone.

Long is one 100,000-page document with a two-level page tree, and its measure is open time, the time from starting to read the file to having page 1 ready to render. The median open time was 0.960 s against 0.924 s, and 0.923 s against 0.911 s on the recheck, inside 1.9.11's range both times. Shared's summed open time was 4.959 s against 4.823 s, also inside it.

Render peak memory medians on the recheck were 440.6 MB on Shared against 408.1 MB, 319.3 MB on Broad against 325.7 MB, 481.6 MB on Color against 495.9 MB, 1,007.3 MB on Lines against 1,008.5 MB and 213.0 MB on Long against 221.7 MB. Shared swings most, from 404.0 to 525.0 MB between 1.9.11's own passes. None is above 1.9.11's range.

1.9.11 ran slower in this session than in its own report: 290.570 s against 242.042 s on regression. Compare 2.0.0 with 1.9.11 as measured here.

## Pixel changes

None. Shared, Broad, Color, Lines and Long were identical on all 821 images, and rendered counts were the same for both builds. The criteria written before the run allowed changes on tiling-pattern pages and on fonts whose Unicode table recovery now succeeds; none of the render sets changed.

## Changes from the previous published record

Against 1.9.11, measured in the same session, two stress inputs changed outcome, both for the better: `PDFBOX-2003-3.pdf` and `PDFBOX-2003-4.pdf` from the PDF Association's PDFBox set failed to save on 1.9.11 and save on 2.0.0 ([outcome-transitions.csv](outcome-transitions.csv)). No rendered page changed status, and no damaged input changed status.

## Build and input identity

- Application: commit `bd3295997ffc887eaeaec7b6aad6387393b58027` on `main`, untagged, file version `2.0.0.0`, built from `git archive` as a Release, framework-dependent, ReadyToRun publish with the codec and engine published the same way, the same flags as the 1.9.11 report. This is a candidate build, not the signed published binary. Later commits change the windows, the Linux and Android apps and the documentation, and leave the engine and these batch commands alone.
- Tested executable SHA-256: `4E56AEAA8B737512228E964806044752F7293016FB86DFF32F2422EE4D7F5856`; application assembly `BA700088E393040978FEFF9DCC693D137130375EBE8EA0E3772502085F6A551A`; engine `09DD47B2B872AEFCA814183161A9EC629EB118846A39BCCE328CA20C28184AC6`.
- Baseline: tag `v1.9.11`, commit `84500e419c422f4e3b759acc3d9539e25c5df860`, executable SHA-256 `6954CA47FF4FB5B4C44B69F3F64CC746F9A10915137F4BC14E13E2BA4977C524`, identical to the executable the 1.9.11 report measured.
- Inputs: the same 47,024 files by collection count as the 1.9.11 report. The Shared, Broad and Color render sets were copied from the corpus and matched by SHA-256, with 0 mismatches.
- Lines and Long come from the corpus repository's `scripts/make_render_stress_inputs.py`, which is seeded and writes the same bytes on every run: `cad-a0-300k-plain.pdf` `2CD217DB62B9FD7DD21BDC239328FE1EF32747CA2E50243E33C9EE1D8A02F061`, `cad-a0-300k-clipped.pdf` `008C7BB6DD92E3690623ADFBF45D756F9BFAC416699F50A5B69BDE2CD14AAC39`, `cad-a0-300k-qq.pdf` `799E0A34C45D8A4EE8E8A74265FE44F7B11980C5C98343271E6C52223B8A9F5E`, and `long-100000-pages.pdf` `45413CF479738ED227D386C6D298C2E1FD199D934038FB245B15D892F4BE1836`, identical to the 1.9.11 report's files.

## Method and limits

The run used the Windows test PC with its AMD Ryzen 7 5700X (8 cores, 16 threads), 31.9 GiB RAM, Windows 11 Pro build 26300 and .NET 10.0.16. Other work on the computer was paused for the run, the host was not certified idle, and caches were not flushed. An earlier start that evening was stopped because other programs were busy, and none of its figures are used.

Before any measurement, the rules for "worse" were written down: any input or page 1.9.11 handled that 2.0.0 does not, any damaged-file crash or timeout, or a 2.0.0 median outside 1.9.11's range on the slow or heavy side, for time or for peak memory, which is then rechecked and investigated. 1.9.11 and 2.0.0 were measured together with no warmup. Regression, standards and the render sets received three measured passes per build, rotating the build order each pass; stress received one pass per build; each damaged input ran alone with a 30-second limit, once per build. Standards and every render set were then rechecked with six more passes of 2.0.0, 1.9.11 and the earlier candidate in balanced order, kept apart in the recheck CSVs. A ratio more than 5 percent worse calls for the earlier candidate in the same session. The commands were `KillerPDF.App.exe --batch-resave` and `--batch-render` as in the 1.9.11 report; Lines rendered page 1 at 7020 pixels and Long page 1 at 1024 pixels.

This measures opening, resaving and rendering time and outcomes. It does not establish rendering fidelity, editing behavior or PDF standards compliance.

- [Summary by collection](benchmark-summary.csv)
- [Measured runs](benchmark-runs.csv)
- [Render summary](render-summary.csv) and [render runs](render-runs.csv)
- [CAD sheet times](lines-per-sheet.csv)
- [Render recheck](range-recheck.csv) and [standards recheck](standards-recheck.csv)
- [Damaged-file status summary](fuzz-summary.csv)
- [Outcome transitions from 1.9.11](outcome-transitions.csv)
