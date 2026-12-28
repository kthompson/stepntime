// Results file format v1; see docs/experiments/0002-stack-spike-harness.md.

export const resultsFormat = 'stepntime-spike-results'
export const decodeFormats = ['ogg', 'mp3', 'wav', 'flac', 'opus'] as const
export const devLoopOses = ['windows', 'linux', 'macos'] as const

export interface InputEvent {
  phase: 'calibration' | 'judgment'
  device: 'keyboard' | 'gamepad'
  lane: number
  injectedNs: number
  osNs: number
  receivedNs: number
  targetS: number
  judgedS: number
}

export interface Results {
  format: typeof resultsFormat
  version: 1
  prototype: { id: string; variant: string | null; name: string; commit: string }
  environment: {
    os: string
    machine: 'local' | 'ci'
    cpu: string
    gpu: string
    audio: { device: string; api: string; sampleRate: number; bufferFrames: number } | null
    display: { refreshHz: number }
    versions: Record<string, string>
  }
  audioClock: { hostNs: number; audioS: number }[] | null
  latency: { reportedMs: number | null; loopbackMs: number[] } | null
  input: { timestampSource: 'os' | 'frame'; calibrationOffsetMs: number; events: InputEvent[] }
  frames: { presentNs: number[] }
  gc: { collector: string; pauses: { startNs: number; durationMs: number; generation: number }[] } | null
  video: { fps: number; samples: { audioS: number; ptsS: number }[] } | null
  decode: { format: string; codec: string; ok: boolean; decodedS: number | null; expectedS: number; note: string }[]
  devLoop: { os: string; build: 'ok' | 'fail'; cleanBuildS: number | null; incrementalBuildS: number | null; note: string }[]
  licence: { blockingCost: boolean; notes: string }
}

export class ResultsError extends Error {
  readonly source: string
  readonly problems: string[]

  constructor(source: string, problems: string[]) {
    super(`${source}: invalid results file\n${problems.map((p) => `  - ${p}`).join('\n')}`)
    this.source = source
    this.problems = problems
  }
}

type Json = unknown

function isObject(value: Json): value is Record<string, Json> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

/** Checks the structure the analysis relies on; it doesn't re-check every leaf type. */
export function parseResults(text: string, source = 'results'): Results {
  let data: Json
  try {
    data = JSON.parse(text)
  } catch (error) {
    throw new ResultsError(source, [`not JSON: ${(error as Error).message}`])
  }
  const problems: string[] = []
  const need = (ok: boolean, problem: string) => {
    if (!ok) problems.push(problem)
  }
  const numbers = (value: Json) => Array.isArray(value) && value.every((n) => typeof n === 'number' && Number.isFinite(n))

  if (!isObject(data)) throw new ResultsError(source, ['top level is not an object'])
  need(data.format === resultsFormat, `format must be "${resultsFormat}"`)
  need(data.version === 1, 'version must be 1')
  need(isObject(data.prototype) && typeof data.prototype.id === 'string', 'prototype.id is required')
  const env = data.environment
  need(isObject(env) && isObject(env.display) && typeof env.display.refreshHz === 'number' && env.display.refreshHz > 0, 'environment.display.refreshHz must be a positive number')
  need(data.audioClock === null || Array.isArray(data.audioClock), 'audioClock must be an array or null')
  need(data.latency === null || (isObject(data.latency) && numbers(data.latency.loopbackMs)), 'latency.loopbackMs must be an array of numbers')
  const input = data.input
  need(isObject(input) && (input.timestampSource === 'os' || input.timestampSource === 'frame'), 'input.timestampSource must be "os" or "frame"')
  need(isObject(input) && typeof input.calibrationOffsetMs === 'number', 'input.calibrationOffsetMs must be a number')
  if (isObject(input) && Array.isArray(input.events)) {
    input.events.forEach((event, i) => {
      const ok =
        isObject(event) &&
        (event.phase === 'calibration' || event.phase === 'judgment') &&
        ['injectedNs', 'osNs', 'receivedNs', 'targetS', 'judgedS'].every((key) => typeof event[key] === 'number')
      need(ok, `input.events[${i}] needs phase and numeric injectedNs, osNs, receivedNs, targetS, judgedS`)
    })
  } else need(false, 'input.events must be an array')
  need(isObject(data.frames) && numbers(data.frames.presentNs), 'frames.presentNs must be an array of numbers')
  need(data.gc === null || (isObject(data.gc) && Array.isArray(data.gc.pauses)), 'gc must be null or have a pauses array')
  need(data.video === null || (isObject(data.video) && typeof data.video.fps === 'number' && Array.isArray(data.video.samples)), 'video must be null or have fps and samples')
  need(Array.isArray(data.decode), 'decode must be an array')
  need(Array.isArray(data.devLoop), 'devLoop must be an array')
  need(isObject(data.licence) && typeof data.licence.blockingCost === 'boolean', 'licence.blockingCost must be a boolean')

  if (problems.length > 0) throw new ResultsError(source, problems)
  return data as unknown as Results
}
