import test from 'node:test';
import assert from 'node:assert/strict';
import { ensureCommandQueue, enqueueBridgeCommand, type CommandQueueHost } from '../src/hooks/commandQueue.ts';

test('ensureCommandQueue initializes queue and drains newline-delimited JSON once', () => {
  const host: CommandQueueHost = {};
  assert.equal(enqueueBridgeCommand(host, { action: 'use', slot: 2 }), true);
  assert.equal(enqueueBridgeCommand(host, { action: 'split', slot: 2, amount: 3 }), true);

  const drained = host.__EVOV_DRAIN_CMDS__?.();
  assert.equal(
    drained,
    '{"action":"use","slot":2}\n{"action":"split","slot":2,"amount":3}'
  );

  // Second drain must be empty so stale commands cannot replay
  assert.equal(host.__EVOV_DRAIN_CMDS__?.(), '');
  assert.equal(host.__EVOV_CMD_QUEUE__?.length, 0);
});

test('enqueueBridgeCommand respects maxQueueLength cap and undefined host', () => {
  assert.equal(enqueueBridgeCommand(undefined, { action: 'close' }), false);

  const host: CommandQueueHost = {};
  assert.equal(enqueueBridgeCommand(host, { action: 'a' }, 2), true);
  assert.equal(enqueueBridgeCommand(host, { action: 'b' }, 2), true);
  assert.equal(enqueueBridgeCommand(host, { action: 'c' }, 2), false);
  assert.equal(ensureCommandQueue(host).length, 2);
});
