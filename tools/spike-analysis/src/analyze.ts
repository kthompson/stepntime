import { decodeFormats, devLoopOses, type Results } from './results.ts'

// Definitions follow docs/experiments/0002-stack-spike-harness.md#analysis.
export const biasLimitMs = 1
export const hitchFactor = 1.5

export function mean(values: number[]): number {
  return values.length === 0 ? NaN : values.reduce((sum, v) => sum + v, 0) / values.length
}

/** Population standard deviation. */
export function sd(values: number[]): number {
  if (values.length === 0) return NaN
  const m = mean(values)
  return Math.sqrt(mean(values.map((v) => (v - m) ** 2)))
}

/** Nearest-rank percentile, p in (0, 100]. */
export function percentile(values: number[], p: number): number {
  if (values.length === 0) return NaN
  const sorted = [...values].sort((a, b) => a - b)
  const rank = Math.max(1, Math.ceil((p / 100) * sorted.length))
  return sorted[rank - 1]!
}

export function maxAbs(values: number[]): number {
  return values.length === 0 ? NaN : Math.max(...values.map(Math.abs))
}

/** Least-squares fit y = intercept + slope × x. */
export function linearFit(xs: number[], ys: number[]): { slope: number; intercept: number } {
  const mx = mean(xs)
  const my = mean(ys)
  let sxy = 0
  let sxx = 0
  xs.forEach((x, i) => {
    sxy += (x - mx) * (ys[i]! - my)
    sxx += (x - mx) ** 2
  })
  const slope = sxy / sxx
  return { slope, intercept: my - slope * mx }
}

const nsToMs = (ns: number) => ns / 1e6

export interface Analysis {
  label: string
  results: Results
  audioClock: { samples: number; durationS: number; jitterSdMs: number; jitterMaxMs: number; rateErrorPpm: number } | null
  latency: { reportedMs: number | null; loopbackMedianMs: number | null } | null
  timestamps: { source: string; events: number; errorP50Ms: number; errorP99Ms: number; delayP50Ms: number; delayP99Ms: number }
  judgment: { calibrationMs: number; reportedCalibrationMs: number; notes: number; biasMs: number; sdMs: number; maxAbsMs: number }
  frames: { count: number; p50Ms: number; p99Ms: number; maxMs: number; hitchLimitMs: number; hitches: number }
  gc: { pauses: number; maxMs: number; totalMs: number } | null
  video: { fps: number; meanMs: number; maxAbsMs: number; finalMs: number; limitMs: number } | null
}

export function analyze(results: Results): Analysis {
  const { prototype } = results
  const label = prototype.variant ? `${prototype.id} (${prototype.variant})` : prototype.id

  let audioClock: Analysis['audioClock'] = null
  if (results.audioClock && results.audioClock.length >= 2) {
    const xs = results.audioClock.map((s) => s.hostNs / 1e9)
    const ys = results.audioClock.map((s) => s.audioS)
    const fit = linearFit(xs, ys)
    const residualsMs = xs.map((x, i) => (ys[i]! - (fit.intercept + fit.slope * x)) * 1000)
    audioClock = {
      samples: xs.length,
      durationS: xs[xs.length - 1]! - xs[0]!,
      jitterSdMs: sd(residualsMs),
      jitterMaxMs: maxAbs(residualsMs),
      rateErrorPpm: (fit.slope - 1) * 1e6,
    }
  }

  const latency = results.latency && {
    reportedMs: results.latency.reportedMs,
    loopbackMedianMs: results.latency.loopbackMs.length > 0 ? percentile(results.latency.loopbackMs, 50) : null,
  }

  const events = results.input.events
  const errors = events.map((e) => nsToMs(e.osNs - e.injectedNs))
  const delays = events.map((e) => nsToMs(e.receivedNs - e.osNs))
  const timestamps = {
    source: results.input.timestampSource,
    events: events.length,
    errorP50Ms: percentile(errors, 50),
    errorP99Ms: percentile(errors, 99),
    delayP50Ms: percentile(delays, 50),
    delayP99Ms: percentile(delays, 99),
  }

  const raw = (phase: string) => events.filter((e) => e.phase === phase).map((e) => (e.judgedS - e.targetS) * 1000)
  const reportedCalibrationMs = results.input.calibrationOffsetMs
  const judged = raw('judgment').map((offset) => offset - reportedCalibrationMs)
  const judgment = {
    calibrationMs: mean(raw('calibration')),
    reportedCalibrationMs,
    notes: judged.length,
    biasMs: mean(judged),
    sdMs: sd(judged),
    maxAbsMs: maxAbs(judged),
  }

  const present = results.frames.presentNs
  const intervals = present.slice(1).map((ns, i) => nsToMs(ns - present[i]!))
  const hitchLimitMs = (hitchFactor * 1000) / results.environment.display.refreshHz
  const frames = {
    count: present.length,
    p50Ms: percentile(intervals, 50),
    p99Ms: percentile(intervals, 99),
    maxMs: intervals.length === 0 ? NaN : Math.max(...intervals),
    hitchLimitMs,
    hitches: intervals.filter((ms) => ms > hitchLimitMs).length,
  }

  const gc = results.gc && {
    pauses: results.gc.pauses.length,
    maxMs: results.gc.pauses.length === 0 ? 0 : Math.max(...results.gc.pauses.map((p) => p.durationMs)),
    totalMs: results.gc.pauses.reduce((sum, p) => sum + p.durationMs, 0),
  }

  let video: Analysis['video'] = null
  if (results.video && results.video.samples.length > 0) {
    const drift = results.video.samples.map((s) => (s.ptsS - s.audioS) * 1000)
    video = {
      fps: results.video.fps,
      meanMs: mean(drift),
      maxAbsMs: maxAbs(drift),
      finalMs: drift[drift.length - 1]!,
      limitMs: 1000 / results.video.fps,
    }
  }

  return { label, results, audioClock, latency, timestamps, judgment, frames, gc, video }
}

export interface Criteria {
  inputBias: boolean
  noHitches: boolean
  decode: boolean
  videoSync: boolean
  licence: boolean
  devLoop: boolean
}

export function checkCriteria(a: Analysis): Criteria {
  const decodeOk = (format: string) => a.results.decode.some((d) => d.format === format && d.ok)
  const buildOk = (os: string) => a.results.devLoop.some((d) => d.os === os && d.build === 'ok')
  return {
    inputBias: Math.abs(a.judgment.biasMs) < biasLimitMs,
    noHitches: a.frames.count > 1 && a.frames.hitches === 0,
    decode: decodeFormats.every(decodeOk),
    videoSync: a.video !== null && a.video.maxAbsMs <= a.video.limitMs,
    licence: !a.results.licence.blockingCost,
    devLoop: devLoopOses.every(buildOk),
  }
}

function ms(value: number | null | undefined, digits = 2): string {
  return value === null || value === undefined || Number.isNaN(value) ? 'n/a' : value.toFixed(digits)
}

const mark = (pass: boolean) => (pass ? '✅' : '❌')
const cell = (text: string) => text.replaceAll('|', '\\|')

function table(title: string, header: string[], rows: string[][]): string {
  return [
    `### ${title}`,
    '',
    `| ${header.join(' | ')} |`,
    `|${header.map(() => '---').join('|')}|`,
    ...rows.map((row) => `| ${row.map(cell).join(' | ')} |`),
    '',
  ].join('\n')
}

/** Renders the report tables, one row per results file, sorted by prototype. */
export function renderReport(all: Results[]): string {
  const analyses = all.map(analyze).sort((a, b) => a.label.localeCompare(b.label))
  const rows = <T>(fn: (a: Analysis) => T[]) => analyses.map((a) => [a.label, ...fn(a).map(String)])
  const sections: string[] = []

  sections.push(
    table(
      'Exit criteria',
      ['Prototype', 'Input bias < 1 ms', 'No hitches', 'Decode', 'Video sync', 'No licence cost', 'Dev loop'],
      rows((a) => {
        const c = checkCriteria(a)
        return [
          `${mark(c.inputBias)} ${ms(a.judgment.biasMs, 3)} ms`,
          `${mark(c.noHitches)} ${a.frames.hitches}`,
          `${mark(c.decode)} ${a.results.decode.filter((d) => d.ok).length}/${decodeFormats.length}`,
          `${mark(c.videoSync)} ${ms(a.video?.maxAbsMs)} ms`,
          mark(c.licence),
          `${mark(c.devLoop)} ${a.results.devLoop.filter((d) => d.build === 'ok').length}/${devLoopOses.length}`,
        ]
      }),
    ),
  )

  sections.push(
    table(
      'Environment',
      ['Prototype', 'Stack', 'Commit', 'OS', 'Machine', 'Audio', 'Refresh (Hz)', 'Versions'],
      rows((a) => {
        const { environment: env, prototype } = a.results
        const audio = env.audio ? `${env.audio.device}, ${env.audio.api}, ${env.audio.sampleRate} Hz, ${env.audio.bufferFrames} frames` : 'none'
        const versions = Object.entries(env.versions).map(([k, v]) => `${k} ${v}`).join(', ')
        return [prototype.name, prototype.commit, env.os, env.machine, audio, env.display.refreshHz, versions]
      }),
    ),
  )

  sections.push(
    table(
      'Audio clock and latency',
      ['Prototype', 'Samples', 'Duration (s)', 'Jitter SD (ms)', 'Jitter max (ms)', 'Rate error (ppm)', 'Reported latency (ms)', 'Loopback median (ms)'],
      rows((a) => [
        a.audioClock?.samples ?? 'n/a',
        ms(a.audioClock?.durationS, 1),
        ms(a.audioClock?.jitterSdMs, 3),
        ms(a.audioClock?.jitterMaxMs, 3),
        ms(a.audioClock?.rateErrorPpm, 1),
        ms(a.latency?.reportedMs, 1),
        ms(a.latency?.loopbackMedianMs, 1),
      ]),
    ),
  )

  sections.push(
    table(
      'Input timestamps',
      ['Prototype', 'Source', 'Events', 'OS error p50 (ms)', 'OS error p99 (ms)', 'Delivery p50 (ms)', 'Delivery p99 (ms)'],
      rows((a) => {
        const t = a.timestamps
        return [t.source, t.events, ms(t.errorP50Ms, 3), ms(t.errorP99Ms, 3), ms(t.delayP50Ms, 3), ms(t.delayP99Ms, 3)]
      }),
    ),
  )

  sections.push(
    table(
      'Judgment',
      ['Prototype', 'Calibration (ms)', 'Reported calibration (ms)', 'Notes', 'Bias (ms)', 'SD (ms)', 'Max abs (ms)'],
      rows((a) => {
        const j = a.judgment
        return [ms(j.calibrationMs, 3), ms(j.reportedCalibrationMs, 3), j.notes, ms(j.biasMs, 3), ms(j.sdMs, 3), ms(j.maxAbsMs, 3)]
      }),
    ),
  )

  sections.push(
    table(
      'Frames and GC',
      ['Prototype', 'Frames', 'p50 (ms)', 'p99 (ms)', 'Max (ms)', 'Hitch limit (ms)', 'Hitches', 'GC pauses', 'GC max (ms)', 'GC total (ms)'],
      rows((a) => {
        const f = a.frames
        return [f.count, ms(f.p50Ms), ms(f.p99Ms), ms(f.maxMs), ms(f.hitchLimitMs), f.hitches, a.gc?.pauses ?? 'n/a', ms(a.gc?.maxMs), ms(a.gc?.totalMs)]
      }),
    ),
  )

  sections.push(
    table(
      'Video drift',
      ['Prototype', 'Video fps', 'Mean (ms)', 'Max abs (ms)', 'Final (ms)', 'Limit (ms)'],
      rows((a) => {
        const v = a.video
        return [v?.fps ?? 'n/a', ms(v?.meanMs), ms(v?.maxAbsMs), ms(v?.finalMs), ms(v?.limitMs)]
      }),
    ),
  )

  sections.push(
    table(
      'Decoding',
      ['Prototype', ...decodeFormats],
      rows((a) =>
        decodeFormats.map((format) => {
          const entry = a.results.decode.find((d) => d.format === format)
          if (!entry) return 'n/a'
          return `${mark(entry.ok)}${entry.note ? ` ${entry.note}` : ''}`
        }),
      ),
    ),
  )

  sections.push(
    table(
      'Dev loop (clean / incremental build, s)',
      ['Prototype', ...devLoopOses],
      rows((a) =>
        devLoopOses.map((os) => {
          const entry = a.results.devLoop.find((d) => d.os === os)
          if (!entry) return 'n/a'
          const times = entry.build === 'ok' ? ` ${ms(entry.cleanBuildS, 0)} / ${ms(entry.incrementalBuildS, 0)}` : ''
          return `${mark(entry.build === 'ok')}${times}${entry.note ? ` ${entry.note}` : ''}`
        }),
      ),
    ),
  )

  sections.push(table('Licence', ['Prototype', 'Blocking cost', 'Notes'], rows((a) => [a.results.licence.blockingCost ? 'yes' : 'no', a.results.licence.notes])))

  return sections.join('\n')
}
