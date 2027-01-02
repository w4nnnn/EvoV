export interface CommandQueueHost {
  __EVOV_CMD_QUEUE__?: string[];
  __EVOV_DRAIN_CMDS__?: () => string;
}

export function ensureCommandQueue(host: CommandQueueHost | undefined): string[] {
  if (!host) return [];
  if (!host.__EVOV_CMD_QUEUE__) {
    host.__EVOV_CMD_QUEUE__ = [];
  }
  if (!host.__EVOV_DRAIN_CMDS__) {
    host.__EVOV_DRAIN_CMDS__ = () => {
      const q = host.__EVOV_CMD_QUEUE__;
      if (!q || q.length === 0) return '';
      const out = q.join('\n');
      q.length = 0;
      return out;
    };
  }
  return host.__EVOV_CMD_QUEUE__;
}

export function enqueueBridgeCommand(
  host: CommandQueueHost | undefined,
  cmd: Record<string, unknown>,
  maxQueueLength = 64
): boolean {
  const q = ensureCommandQueue(host);
  if (!host || q.length >= maxQueueLength) {
    return false;
  }
  q.push(JSON.stringify(cmd));
  return true;
}
