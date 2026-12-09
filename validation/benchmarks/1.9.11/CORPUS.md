# KillerPDF 1.9.11 corpus report

Test date: 2026-12-09

The KillerPDF 1.9.11 candidate build opened a 100,000-page document in 1.2 seconds against 1.9.10's 4.3 seconds, with half the peak memory, and rendered three 300,000-line A0 CAD sheets in 12.1 seconds against 21.8. It saved 41,505 of the 46,944 inputs in the three normal collections, with every input giving exactly the same outcome as 1.9.10 in the same session, and resaved the public regression set in 250.4 seconds against 290.6. A separate gate tested all 80 damaged inputs and recorded 0 crashes and 0 timeouts, identical to 1.9.10 file for file. All 821 rendered images are pixel-identical to 1.9.10. Two peak memory medians landed past 1.9.10's measured range in the first passes; the rechecks put standards back level with 1.9.10, and left the CAD sheets about 15 MB higher, which the extra render workers account for.

## Results

Counts are per pass, not the sum of repeated passes. Every pass returned the same outcome for every input, and the same outcome as 1.9.10.

| Collection | Inputs | Saved | Skipped | Save failures | 1.9.11 median s | 1.9.11 range | 1.9.10 median s | 1.9.10 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Public regression | 16,696 | 15,478 | 1,069 | 149 | 250.425 | 247.050 to 252.599 | 290.552 | 257.851 to 301.851 |
| Standards and color | 649 | 399 | 230 | 20 | 7.395 | 7.355 to 7.686 | 7.979 | 7.902 to 8.527 |
| Private stress | 29,599 | 25,628 | 2,712 | 1,259 | 570.460 | One pass | 623.681 | One pass |
| Damaged-file safety | 80 | 0 | 78 | 2 | Separate timeout gate | | | |

Peak working set on regression was 701.9 to 704.4 MB against 1.9.10's 704.2 to 704.3 MB. Stress, measured once per build, peaked at 1,106.0 MB against 1,137.7 MB.

Standards first peaked at a median of 703.5 MB against 1.9.10's 702.3 to 703.4 MB. Five more alternating passes per build gave 1.9.11 a median of 705.2 MB against 1.9.10's 703.4 MB, so ten more alternating passes per build followed, with the working set sampled every 25 ms. Those gave 1.9.11 a median of 703.75 MB (703.2 to 706.7) against 1.9.10's 704.2 MB (702.1 to 705.8). Over all 18 passes per build, the medians are 703.7 MB for 1.9.11 and 703.45 MB for 1.9.10, inside about 4 MB of pass-to-pass spread, so the first figure was run-to-run spread. In every timeline pass of both builds the peak came 1.3 to 2.5 seconds into the batch, on a different small file each time. [range-recheck.csv](range-recheck.csv) has every recheck pass.

## Rendering

Summed per-page render time, three measured passes per build in rotating order. Shared, Broad and Color are the same page sets as the [1.9.10 report](../1.9.10/CORPUS.md). Lines and Long are new in this report and are generated, not taken from the corpus (see Build and input identity).

| Set | Pages | Rendered | 1.9.11 median s | 1.9.11 range | 1.9.10 median s | 1.9.10 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Shared | 600 | 570 | 44.288 | 41.501 to 44.627 | 43.880 | 43.656 to 48.313 |
| Broad | 74 | 72 | 11.324 | 11.195 to 11.466 | 12.109 | 11.989 to 12.516 |
| Color | 175 | 175 | 21.355 | 21.109 to 21.682 | 21.684 | 21.569 to 22.859 |
| Lines | 3 | 3 | 12.057 | 11.819 to 12.119 | 21.828 | 21.279 to 22.363 |
| Long | 1 | 1 | 0.062 | 0.061 to 0.096 | 0.100 | 0.077 to 0.111 |

Lines is three A0 sheets of 300,000 short stroked lines each, rendered at 7020 by 4966 pixels: one plain, one under a triangle clip, and one with a save and restore around every stroke. In five more alternating passes per build, the per-sheet medians were 3.784 s against 5.962 s plain, 4.247 s against 9.055 s clipped, and 4.249 s against 6.465 s with save and restore ([lines-per-sheet.csv](lines-per-sheet.csv)). The batch renders the three sheets at once, so each sheet shares the processor with the other two and takes longer than it would alone.

Long is one 100,000-page document with a two-level page tree, and its measure is open time, the time from starting to read the file to having page 1 ready to render. The median open time was 1.203 s against 4.332 s (1.062 to 1.204 against 4.011 to 4.454), and peak memory was 222.1 MB against 464.4 MB. Open time fell on the other sets too: Shared's summed open time was 6.060 s against 7.024 s.

Render peak memory medians were 471.5 MB on Shared against 1.9.10's 564.8 MB, 319.8 MB on Broad against 316.7 MB, and 482.4 MB on Color against 478.8 MB, all inside 1.9.10's range. Lines' first median was 1,019.1 MB against 914.2 MB (range 900.8 to 975.2). Five more alternating passes per build gave 1.9.11 a median of 970.7 MB (952.7 to 1,024.6) against 1.9.10's 955.3 MB (897.5 to 968.9). Large pages now render on three quarters of the logical processors, at most 12, instead of at most 4, and the extra workers each hold a line's coverage while it is drawn, which the criteria written before the run expected.

1.9.10 ran slower in this session than in its own report: 290.552 s against 235.784 s on regression. Its executable is byte-identical to the one that report measured, so the difference is the session, not the build. Compare 1.9.11 with 1.9.10 as measured here.

## Pixel changes

None. Shared, Broad, Color, Lines and Long were identical on all 821 images. The criteria written before the run expected identical pixels from the parallel stroke drawing and the higher worker count, and rendered counts were the same for both builds.

## Changes from the previous published record

Against 1.9.10, measured in the same session, no input changed outcome in any collection, no rendered page changed status, and no damaged input changed status. [outcome-transitions.csv](outcome-transitions.csv) is empty for that reason.

## Build and input identity

- Application: commit `66bf3651eb67554ecaf3630f6d17db498871f678` on `main`, untagged, file version `1.9.11.0`, built from `git archive` as a Release, framework-dependent, ReadyToRun publish with the codec and engine published the same way, the same flags as the 1.9.10 report. This is a candidate build, not the signed published binary.
- Tested executable SHA-256: `A311B692223B801D570073FB8335A273718A2E030FB48B18B4F7B58EABFC1466`.
- Baseline: tag `v1.9.10`, commit `e1912a3d76f5e5a7aab28415c3e06be62cf2836e`, executable SHA-256 `40D0281DCD59122C90F76FFEEC5422C117289EBC75AECA2C6FC854DC6BA7F5FF`, the same executable hash as the 1.9.10 report.
- Both payloads were built a second time for the standards recheck and matched the first builds' SHA-256 manifests file for file.
- Inputs: the same 47,024 files by collection count as the 1.9.10 report. The Shared, Broad and Color render sets were copied from the corpus and matched by SHA-256, with 0 mismatches.
- Lines and Long come from the corpus repository's `scripts/make_render_stress_inputs.py`, which is seeded and writes the same bytes on every run: `cad-a0-300k-plain.pdf` `2CD217DB62B9FD7DD21BDC239328FE1EF32747CA2E50243E33C9EE1D8A02F061`, `cad-a0-300k-clipped.pdf` `008C7BB6DD92E3690623ADFBF45D756F9BFAC416699F50A5B69BDE2CD14AAC39`, `cad-a0-300k-qq.pdf` `799E0A34C45D8A4EE8E8A74265FE44F7B11980C5C98343271E6C52223B8A9F5E`, and `long-100000-pages.pdf` `45413CF479738ED227D386C6D298C2E1FD199D934038FB245B15D892F4BE1836`.

## Method and limits

The run used SHREDDER with its AMD Ryzen 7 5700X (8 cores, 16 threads), 31.9 GiB RAM, Windows 11 Pro build 26300 and .NET 10.0.15. The host was not certified idle, and caches were not flushed.

Before any measurement, the rules for "worse" were written down: any input or page 1.9.10 handled that 1.9.11 does not, any damaged-file crash or timeout, or a 1.9.11 median outside 1.9.10's range on the slow or heavy side, for time or for peak memory, which is then investigated. 1.9.10 and 1.9.11 were measured together with no warmup. Regression, standards and the render sets received three measured passes per build, rotating the build order each pass; stress received one pass per build; each damaged input ran alone with a 30-second limit, once per build. The two range flags were rechecked afterward with extra alternating passes, kept apart in the recheck CSV. The commands were `KillerPDF.App.exe --batch-resave` and `--batch-render` as in the 1.9.10 report; Lines rendered page 1 at 7020 pixels and Long page 1 at 1024 pixels. The CSVs carry both builds' passes from this session, marked by version, because the 1.9.10 figures above are this session's baseline rather than the 1.9.10 report's.

This measures opening, resaving and rendering time and outcomes. It does not establish rendering fidelity, editing behavior or PDF standards compliance.

- [Summary by collection](benchmark-summary.csv)
- [Measured runs](benchmark-runs.csv)
- [Render summary](render-summary.csv) and [render runs](render-runs.csv)
- [CAD sheet times](lines-per-sheet.csv)
- [Range recheck](range-recheck.csv)
- [Damaged-file status summary](fuzz-summary.csv)
- [Outcome transitions from 1.9.10](outcome-transitions.csv)
