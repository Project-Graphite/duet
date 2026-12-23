const number = (name, otherwise) => {
  const value = Number(process.env[name] ?? otherwise);
  if (!(value >= 0)) throw new Error(`${name} must be a number`);
  return value;
};

export function readSettings() {
  const host = process.env.HOST?.toLowerCase();
  if (!/^[a-z0-9.-]+(:\d+)?$/.test(host ?? '')) throw new Error('Set HOST to the public name of this server, such as duet.example.com');
  return {
    host,
    port: number('PORT', 8080),
    database: `${process.env.DATA ?? '/data'}/relay.db`,
    monthlyBytes: number('MONTHLY_GB', 100) * 1e9 || Infinity,
    bytesPerSecond: number('SPEED_MBPS', 50) * 125_000 || Number.MAX_SAFE_INTEGER,
    proxies: number('PROXIES', 1),
  };
}
