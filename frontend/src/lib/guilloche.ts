/**
 * The fine interlaced line work printed on banknotes is called guilloche. Historically it was made with a
 * geared lathe; mathematically it is a wave wrapped around a circle. Each product gets its own parameters,
 * so each has a recognisable pattern, as each banknote does.
 */
export interface GuillocheSpec { lobes: number; depth: number; strands: number; twist: number; radius: number }

/** One closed strand: a circle of `radius` whose distance from the centre swings `lobes` times. */
export function strandPath(spec: GuillocheSpec, phase: number, size = 200): string {
  const steps = spec.lobes * 40;
  const centre = size / 2;
  let path = '';
  for (let i = 0; i <= steps; i++) {
    const angle = (i / steps) * Math.PI * 2;
    const swing = Math.sin(angle * spec.lobes + phase) + 0.35 * Math.sin(angle * spec.lobes * spec.twist - phase * 2);
    const r = (spec.radius + spec.depth * swing) * centre;
    path += `${i === 0 ? 'M' : 'L'}${(centre + r * Math.cos(angle)).toFixed(1)} ${(centre + r * Math.sin(angle)).toFixed(1)}`;
  }
  return path + 'Z';
}

export function strands(spec: GuillocheSpec): string[] {
  return Array.from({ length: spec.strands }, (_, i) => strandPath(spec, (i / spec.strands) * Math.PI * 2));
}

export const patterns = {
  Savings: { lobes: 8, depth: 0.17, strands: 9, twist: 2, radius: 0.62 },
  FixedDeposit: { lobes: 12, depth: 0.13, strands: 8, twist: 1, radius: 0.68 },
  MutualFund: { lobes: 5, depth: 0.26, strands: 12, twist: 2, radius: 0.5 },
  ManagedPortfolio: { lobes: 16, depth: 0.2, strands: 10, twist: 0.5, radius: 0.56 },
  Loan: { lobes: 6, depth: 0.2, strands: 9, twist: 3, radius: 0.58 },
  brand: { lobes: 18, depth: 0.22, strands: 16, twist: 0.5, radius: 0.56 },
} satisfies Record<string, GuillocheSpec>;

export type PatternName = keyof typeof patterns;
