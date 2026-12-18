# KillerPDF 2.0.0 corpus report

Test date: 2026-12-18

The KillerPDF 2.0.0 candidate build saved 41,507 of the 46,944 inputs in the three normal collections, two more than 1.9.11 in the same session, and no input 1.9.11 saved failed. It resaved the public regression set in 234.5 seconds against 264.6 and rendered three 300,000-line A0 CAD sheets in 12.0 seconds against 11.7, inside 1.9.11's range after rechecks. A separate gate tested all 80 damaged inputs and recorded 0 crashes and 0 timeouts, identical to 1.9.11 file for file. All 821 rendered images are pixel-identical to 1.9.11. Two render medians landed past 1.9.11's measured range in the first passes, and the rechecks put both back inside it.

The first run on December 18 measured an earlier candidate, `0d7d2bf`. Its rechecks found Shared, Broad and Color render time 5 to 8 percent above 1.9.11's range. The slowdown traced to the font Unicode table recovery added for issue 572, which searched every table it read, including the well-formed ones, for keywords run together. `a7ed94b` runs that search only when a keyword actually touches its neighbor, and the whole run was repeated on that build.

## Results

Counts are per pass, not the sum of repeated passes. Every pass of each build returned the same outcome for every input.

| Collection | Inputs | Saved | Skipped | Save failures | 2.0.0 median s | 2.0.0 range | 1.9.11 median s | 1.9.11 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Public regression | 16,696 | 15,478 | 1,069 | 149 | 234.489 | 229.628 to 255.507 | 264.605 | 259.238 to 279.715 |
| Standards and color | 649 | 399 | 230 | 20 | 7.710 | 7.236 to 7.743 | 7.693 | 7.110 to 12.248 |
| Private stress | 29,599 | 25,630 | 2,712 | 1,257 | 581.324 | One pass | 587.661 | One pass |
| Damaged-file safety | 80 | 0 | 78 | 2 | Separate timeout gate | | | |

Peak working set on regression was 701.5 to 704.0 MB against 1.9.11's 701.8 to 703.8 MB, and on standards 703.8 to 706.8 MB against 704.0 to 705.7 MB, with medians of 705.0 against 705.2. Stress, measured once per build, peaked at 1,123.3 MB against 1,113.8 MB, under the 5 percent allowed for a single pass.

## Rendering

Summed per-page render time, three measured passes per build in rotating order. Shared, Broad and Color are the same page sets as the [1.9.11 report](../1.9.11/CORPUS.md). Lines and Long are generated, not taken from the corpus (see Build and input identity).

| Set | Pages | Rendered | 2.0.0 median s | 2.0.0 range | 1.9.11 median s | 1.9.11 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Shared | 600 | 570 | 45.481 | 43.566 to 46.019 | 44.500 | 44.150 to 47.366 |
| Broad | 74 | 72 | 11.161 | 11.055 to 11.833 | 11.613 | 11.338 to 11.640 |
| Color | 175 | 175 | 21.388 | 21.268 to 22.343 | 21.930 | 21.901 to 22.587 |
| Lines | 3 | 3 | 11.969 | 11.600 to 12.029 | 11.719 | 11.344 to 11.956 |
| Long | 1 | 1 | 0.083 | 0.081 to 0.087 | 0.087 | 0.082 to 0.089 |

Lines render time and Long peak memory landed above 1.9.11's range in these passes, so every render set got five more alternating passes per build. Those gave Lines 12.340 s (11.433 to 13.441) against 13.097 s (11.446 to 15.501) and Long's peak memory 223.4 MB (219.8 to 223.6) against 220.3 MB (219.0 to 223.4), both inside 1.9.11's range, so the first figures were run-to-run spread. The other three sets stayed inside 1.9.11's range on the rechecks too: Shared 45.149 s against 44.878 s, Broad 11.547 s against 11.999 s and Color 22.695 s against 23.121 s. [range-recheck.csv](range-recheck.csv) has every recheck pass.

Lines is three A0 sheets of 300,000 short stroked lines each, rendered at 7020 by 4966 pixels: one plain, one under a triangle clip, and one with a save and restore around every stroke. In the five recheck passes per build, the per-sheet medians were 3.883 s against 4.117 s plain, 4.096 s against 4.397 s clipped, and 4.361 s against 4.583 s with save and restore ([lines-per-sheet.csv](lines-per-sheet.csv)). The batch renders the three sheets at once, so each sheet shares the processor with the other two and takes longer than it would alone.

Long is one 100,000-page document with a two-level page tree, and its measure is open time, the time from starting to read the file to having page 1 ready to render. The median open time was 1.209 s against 1.219 s. Shared's summed open time was 5.886 s against 6.352 s.

Render peak memory medians were 426.6 MB on Shared against 439.8 MB, 310.3 MB on Broad against 322.5 MB, 477.8 MB on Color against 487.7 MB and 1,004.8 MB on Lines against 997.7 MB, all inside 1.9.11's range.

1.9.11 ran slower in this session than in its own report: 264.605 s against 242.042 s on regression. Compare 2.0.0 with 1.9.11 as measured here.

## Pixel changes

None. Shared, Broad, Color, Lines and Long were identical on all 821 images, and rendered counts were the same for both builds. The criteria written before the run allowed changes on tiling-pattern pages and on fonts whose Unicode table recovery now succeeds; none of the render sets changed.

## Changes from the previous published record

Against 1.9.11, measured in the same session, two stress inputs changed outcome, both for the better: `PDFBOX-2003-3.pdf` and `PDFBOX-2003-4.pdf` from the PDF Association's PDFBox set failed to save on 1.9.11 and save on 2.0.0 ([outcome-transitions.csv](outcome-transitions.csv)). No rendered page changed status, and no damaged input changed status.

## Build and input identity

- Application: commit `a7ed94bb728869c49fab2b3a53e2e65256258fcf` on `main`, untagged, file version `2.0.0.0`, built from `git archive` as a Release, framework-dependent, ReadyToRun publish with the codec and engine published the same way, the same flags as the 1.9.11 report. This is a candidate build, not the signed published binary. A later commit, `7169920`, changes only how the Stamp window burns an image watermark, which these batch commands do not run.
- Tested executable SHA-256: `4E56AEAA8B737512228E964806044752F7293016FB86DFF32F2422EE4D7F5856`; application assembly `7A28DFFF344F0E60ED8DF200057E57832C89EE08F8BC4540559F51B62F5EE7A1`; engine `DD233AA260C07183941587CF4A3FB883F5CAC6D2E6FCD7FE468B3C786CB3B420`.
- Baseline: tag `v1.9.11`, commit `84500e419c422f4e3b759acc3d9539e25c5df860`, executable SHA-256 `6954CA47FF4FB5B4C44B69F3F64CC746F9A10915137F4BC14E13E2BA4977C524`, identical to the executable the 1.9.11 report measured.
- Inputs: the same 47,024 files by collection count as the 1.9.11 report. The Shared, Broad and Color render sets were copied from the corpus and matched by SHA-256, with 0 mismatches.
- Lines and Long come from the corpus repository's `scripts/make_render_stress_inputs.py`, which is seeded and writes the same bytes on every run: `cad-a0-300k-plain.pdf` `2CD217DB62B9FD7DD21BDC239328FE1EF32747CA2E50243E33C9EE1D8A02F061`, `cad-a0-300k-clipped.pdf` `008C7BB6DD92E3690623ADFBF45D756F9BFAC416699F50A5B69BDE2CD14AAC39`, `cad-a0-300k-qq.pdf` `799E0A34C45D8A4EE8E8A74265FE44F7B11980C5C98343271E6C52223B8A9F5E`, and `long-100000-pages.pdf` `45413CF479738ED227D386C6D298C2E1FD199D934038FB245B15D892F4BE1836`, identical to the 1.9.11 report's files.

## Method and limits

The run used SHREDDER with its AMD Ryzen 7 5700X (8 cores, 16 threads), 31.9 GiB RAM, Windows 11 Pro build 26300 and .NET 10.0.16. The host was not certified idle, and caches were not flushed.

Before any measurement, the rules for "worse" were written down: any input or page 1.9.11 handled that 2.0.0 does not, any damaged-file crash or timeout, or a 2.0.0 median outside 1.9.11's range on the slow or heavy side, for time or for peak memory, which is then rechecked and investigated. 1.9.11 and 2.0.0 were measured together with no warmup. Regression, standards and the render sets received three measured passes per build, rotating the build order each pass; stress received one pass per build; each damaged input ran alone with a 30-second limit, once per build. Every render set was then rechecked with five more alternating passes per build, kept apart in the recheck CSV. The commands were `KillerPDF.App.exe --batch-resave` and `--batch-render` as in the 1.9.11 report; Lines rendered page 1 at 7020 pixels and Long page 1 at 1024 pixels.

This measures opening, resaving and rendering time and outcomes. It does not establish rendering fidelity, editing behavior or PDF standards compliance.

- [Summary by collection](benchmark-summary.csv)
- [Measured runs](benchmark-runs.csv)
- [Render summary](render-summary.csv) and [render runs](render-runs.csv)
- [CAD sheet times](lines-per-sheet.csv)
- [Range recheck](range-recheck.csv)
- [Damaged-file status summary](fuzz-summary.csv)
- [Outcome transitions from 1.9.11](outcome-transitions.csv)
