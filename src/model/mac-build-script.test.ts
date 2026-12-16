import { describe, expect, it } from 'bun:test';
import { spawnSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';

const script = path.resolve(import.meta.dir, '../../dist/platforms/mac/steps/build.sh');
const unityExecutable = '/Applications/Unity/Hub/Editor/$UNITY_VERSION/Unity.app/Contents/MacOS/Unity';

// Runs the script's real flag setup and run_unity_build, printing Unity's arguments instead of launching it.
function unityArguments(env: Record<string, string>) {
  const source = fs.readFileSync(script, 'utf8');
  const start = source.indexOf('QUIT_FLAG="-quit"');
  const end = source.indexOf('\n}\n', source.indexOf('run_unity_build() {')) + 3;
  const section = source.slice(start, end);
  if (start === -1 || !section.includes(unityExecutable)) throw new Error('build.sh no longer has the expected layout');

  const run = spawnSync('bash', ['-c', `${section.replace(unityExecutable, `printf '%s\\n'`)}\nrun_unity_build`], {
    env: { PATH: process.env.PATH ?? '', ...env },
    encoding: 'utf8',
  });
  expect(run.stderr).toBe('');
  expect(run.status).toBe(0);

  return run.stdout.split('\n');
}

describe('mac build.sh', () => {
  it('passes -nographics by default', () => {
    expect(unityArguments({ BUILD_TARGET: 'iOS' })).toContain('-nographics');
  });

  it('drops -nographics when enableGpu is set, and keeps the other flags', () => {
    const args = unityArguments({ BUILD_TARGET: 'iOS', ENABLE_GPU: 'true' });

    expect(args).not.toContain('-nographics');
    expect(args.slice(0, 5)).toEqual(['-logFile', '-', '-quit', '-batchmode', '-username']);
  });
});
