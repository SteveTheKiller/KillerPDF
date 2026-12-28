# KillerPDF 1.9.11 corpus report

Test date: 2026-12-10

The KillerPDF 1.9.11 candidate build opened a 100,000-page document in 1.2 seconds against 1.9.10's 4.1 seconds, with half the peak memory, and rendered three 300,000-line A0 CAD sheets in 11.0 seconds against 21.7. It saved 41,505 of the 46,944 inputs in the three normal collections, with every input giving exactly the same outcome as 1.9.10 in the same session, and resaved the public regression set in 242.0 seconds against 250.8. A separate gate tested all 80 damaged inputs and recorded 0 crashes and 0 timeouts, identical to 1.9.10 file for file. All 821 rendered images are pixel-identical to 1.9.10. Five render medians landed past 1.9.10's measured range in the first passes; the rechecks put four of them back inside it, and left the CAD sheets about 40 MB higher in peak memory, which the extra render workers account for.

This report replaces the December 9 report for 1.9.11, which measured an earlier candidate, `66bf365`. Ten engine commits landed after that build, including faster paths for dashed strokes, thin shapes, clipped thin strokes and tall opaque paints, a Group 3 fax decoding fix, and two concurrency fixes, so the whole run was repeated on the build that ships.

## Results

Counts are per pass, not the sum of repeated passes. Every pass returned the same outcome for every input, and the same outcome as 1.9.10.

| Collection | Inputs | Saved | Skipped | Save failures | 1.9.11 median s | 1.9.11 range | 1.9.10 median s | 1.9.10 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Public regression | 16,696 | 15,478 | 1,069 | 149 | 242.042 | 238.724 to 242.761 | 250.771 | 245.626 to 285.227 |
| Standards and color | 649 | 399 | 230 | 20 | 7.432 | 7.389 to 7.552 | 7.940 | 7.348 to 8.457 |
| Private stress | 29,599 | 25,628 | 2,712 | 1,259 | 539.362 | One pass | 596.564 | One pass |
| Damaged-file safety | 80 | 0 | 78 | 2 | Separate timeout gate | | | |

Peak working set on regression was 707.4 to 707.6 MB against 1.9.10's 707.5 to 707.8 MB, and on standards 705.8 to 706.6 MB against 706.2 to 707.8 MB. Stress, measured once per build, peaked at 1,116.0 MB against 1,140.7 MB.

## Rendering

Summed per-page render time, three measured passes per build in rotating order. Shared, Broad and Color are the same page sets as the [1.9.10 report](../1.9.10/CORPUS.md). Lines and Long are generated, not taken from the corpus (see Build and input identity).

| Set | Pages | Rendered | 1.9.11 median s | 1.9.11 range | 1.9.10 median s | 1.9.10 range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Shared | 600 | 570 | 45.154 | 42.918 to 45.553 | 43.969 | 43.899 to 44.510 |
| Broad | 74 | 72 | 11.208 | 10.941 to 11.212 | 12.162 | 11.872 to 12.294 |
| Color | 175 | 175 | 22.043 | 21.543 to 22.375 | 21.667 | 21.573 to 22.027 |
| Lines | 3 | 3 | 11.007 | 10.764 to 11.236 | 21.747 | 21.345 to 23.180 |
| Long | 1 | 1 | 0.084 | 0.070 to 0.088 | 0.077 | 0.076 to 0.081 |

Shared, Color and Long render time landed above 1.9.10's range in these passes, so each set got five more alternating passes per build. Those gave Shared 42.833 s (42.462 to 43.467) against 43.649 s (42.994 to 44.785), Color 22.122 s (21.501 to 22.314) against 21.665 s (20.878 to 22.631), and Long's page 81 ms (74 to 88) against 80 ms (76 to 91), all inside 1.9.10's range, so the first figures were run-to-run spread. [range-recheck.csv](range-recheck.csv) has every recheck pass.

Lines is three A0 sheets of 300,000 short stroked lines each, rendered at 7020 by 4966 pixels: one plain, one under a triangle clip, and one with a save and restore around every stroke. In the five recheck passes per build, the per-sheet medians were 3.320 s against 6.449 s plain, 3.527 s against 9.399 s clipped, and 3.710 s against 6.804 s with save and restore ([lines-per-sheet.csv](lines-per-sheet.csv)). The batch renders the three sheets at once, so each sheet shares the processor with the other two and takes longer than it would alone.

Long is one 100,000-page document with a two-level page tree, and its measure is open time, the time from starting to read the file to having page 1 ready to render. The median open time was 1.152 s against 4.128 s (1.119 to 1.319 against 4.028 to 4.408), and peak memory was 221.5 MB against 468.3 MB. Open time fell on the other sets too: Shared's summed open time was 6.050 s against 6.914 s.

Render peak memory medians were 542.1 MB on Shared against 1.9.10's 541.6 MB and 327.4 MB on Broad against 322.0 MB, both inside 1.9.10's range. Color's first median was 502.9 MB against 486.2 MB (range 477.7 to 501.4); its five recheck passes gave 511.0 MB (478.1 to 527.1) against 507.9 MB (480.9 to 512.2), inside the range. Lines' first median was 1,005.4 MB against 951.7 MB (range 926.4 to 964.5), and its recheck passes gave 995.7 MB (935.1 to 1,008.7) against 956.7 MB (929.7 to 974.0). Large pages render on three quarters of the logical processors, at most 12, instead of at most 4, and the extra workers each hold a line's coverage while it is drawn, which the criteria written before the December 9 run expected. To check that the later commits added nothing, ten more alternating passes compared this build with the December 9 candidate on Lines: 1,000.3 MB against 1,003.9 MB median peak, and 10.8 s against 11.8 s summed render time.

1.9.10 ran slower in this session than in its own report: 250.771 s against 235.784 s on regression. Compare 1.9.11 with 1.9.10 as measured here.

## Pixel changes

None. Shared, Broad, Color, Lines and Long were identical on all 821 images. The criteria written before the run expected identical pixels from the new stroke and paint paths, and allowed a change only on Group 3 fax images with undeclared end-of-line codes; none of the render sets changed, and rendered counts were the same for both builds.

## Changes from the previous published record

Against 1.9.10, measured in the same session, no input changed outcome in any collection, no rendered page changed status, and no damaged input changed status. [outcome-transitions.csv](outcome-transitions.csv) is empty for that reason.

## Build and input identity

- Application: commit `0e910625c82966fb5c8aaa43639abc63c79add02` on `main`, untagged, file version `1.9.11.0`, built from `git archive` as a Release, framework-dependent, ReadyToRun publish with the codec and engine published the same way, the same flags as the 1.9.10 report. This is a candidate build, not the signed published binary.
- Tested executable SHA-256: `6954CA47FF4FB5B4C44B69F3F64CC746F9A10915137F4BC14E13E2BA4977C524`; application assembly `77F2858CF02E47198DDA3A1AF90C85E43787089665B3DF3FCC7CFF55B47647CE`; engine `15E08D5E0D3CCD3E04D088D1F4EF492AB68AA0EC7B952A681405B3499147BA3F`.
- Baseline: tag `v1.9.10`, commit `e1912a3d76f5e5a7aab28415c3e06be62cf2836e`, executable SHA-256 `5B1B94C957A31C392B74A9FBB1B353EFE14FCEAAF2CA124F634660137E02A503`. The .NET 10.0.16 SDK was installed after the 1.9.10 report and the December 9 run, so both builds here were compiled with it and their hashes differ from those reports' builds. Both sides used the same toolchain and runtime.
- Inputs: the same 47,024 files by collection count as the 1.9.10 report. The Shared, Broad and Color render sets were copied from the corpus and matched by SHA-256, with 0 mismatches.
- Lines and Long come from the corpus repository's `scripts/make_render_stress_inputs.py`, which is seeded and writes the same bytes on every run: `cad-a0-300k-plain.pdf` `2CD217DB62B9FD7DD21BDC239328FE1EF32747CA2E50243E33C9EE1D8A02F061`, `cad-a0-300k-clipped.pdf` `008C7BB6DD92E3690623ADFBF45D756F9BFAC416699F50A5B69BDE2CD14AAC39`, `cad-a0-300k-qq.pdf` `799E0A34C45D8A4EE8E8A74265FE44F7B11980C5C98343271E6C52223B8A9F5E`, and `long-100000-pages.pdf` `45413CF479738ED227D386C6D298C2E1FD199D934038FB245B15D892F4BE1836`, identical to the December 9 files.

## Method and limits

The run used the Windows test PC with its AMD Ryzen 7 5700X (8 cores, 16 threads), 31.9 GiB RAM, Windows 11 Pro build 26300 and .NET 10.0.16. The host was not certified idle, and caches were not flushed.

Before any measurement, the rules for "worse" were written down: any input or page 1.9.10 handled that 1.9.11 does not, any damaged-file crash or timeout, or a 1.9.11 median outside 1.9.10's range on the slow or heavy side, for time or for peak memory, which is then investigated. 1.9.10 and 1.9.11 were measured together with no warmup. Regression, standards and the render sets received three measured passes per build, rotating the build order each pass; stress received one pass per build; each damaged input ran alone with a 30-second limit, once per build. The five range flags were rechecked afterward with five more alternating passes per build, and Lines memory with ten alternating passes against the December 9 candidate, all kept apart in the recheck CSV. The commands were `KillerPDF.App.exe --batch-resave` and `--batch-render` as in the 1.9.10 report; Lines rendered page 1 at 7020 pixels and Long page 1 at 1024 pixels. The CSVs carry both builds' passes from this session, marked by version, because the 1.9.10 figures above are this session's baseline rather than the 1.9.10 report's.

This measures opening, resaving and rendering time and outcomes. It does not establish rendering fidelity, editing behavior or PDF standards compliance.

- [Summary by collection](benchmark-summary.csv)
- [Measured runs](benchmark-runs.csv)
- [Render summary](render-summary.csv) and [render runs](render-runs.csv)
- [CAD sheet times](lines-per-sheet.csv)
- [Range recheck](range-recheck.csv)
- [Damaged-file status summary](fuzz-summary.csv)
- [Outcome transitions from 1.9.10](outcome-transitions.csv)
