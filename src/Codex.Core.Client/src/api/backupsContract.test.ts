import { describe, expect, it } from 'vitest';
import backups from '../../../Codex.TestSupport/Fixtures/backups.json';
import type { Backups } from './backups';

// The same JSON file the C# DtoFixtureTests round-trip. `satisfies` makes tsc fail if a type drifts from it; the
// unions are widened to string there, since a JSON import has no literal types.
type Widened<T> = T extends string
  ? string
  : T extends (infer U)[]
    ? Widened<U>[]
    : T extends object
      ? { [K in keyof T]: Widened<T[K]> }
      : T;

const roundTrip = <T>(value: T): T => JSON.parse(JSON.stringify(value)) as T;

describe('backups contract fixture', () => {
  it('BackupsDto round-trips', () => {
    const typed = backups satisfies Widened<Backups>;
    expect(roundTrip(typed)).toEqual(backups);
    expect(backups.runs.map((run) => run.result)).toEqual([
      'queued',
      'failed',
      'done',
      'done',
      'done',
    ]);
  });
});
