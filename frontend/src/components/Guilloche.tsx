import { memo, useMemo } from 'react';
import { patterns, strands, type PatternName } from '../lib/guilloche';

/** Decorative, so hidden from screen readers. Colour comes from CSS `color`. */
export const Guilloche = memo(function Guilloche({ pattern, className = '', strokeWidth = 0.5 }: {
  pattern: PatternName; className?: string; strokeWidth?: number;
}) {
  const paths = useMemo(() => strands(patterns[pattern]), [pattern]);
  return (
    <svg className={`guilloche ${className}`} viewBox="0 0 200 200" aria-hidden="true" focusable="false">
      <g fill="none" stroke="currentColor" strokeWidth={strokeWidth}>
        {paths.map((d, i) => <path key={i} d={d} pathLength={1} />)}
      </g>
    </svg>
  );
});

export function Logo() {
  return (
    <span className="logo">
      <svg viewBox="0 0 64 64" aria-hidden="true" width="30" height="30">
        <g fill="none" stroke="currentColor" strokeWidth="3">
          <ellipse cx="32" cy="32" rx="28" ry="11" />
          <ellipse cx="32" cy="32" rx="28" ry="11" transform="rotate(60 32 32)" />
          <ellipse cx="32" cy="32" rx="28" ry="11" transform="rotate(120 32 32)" />
        </g>
        <circle cx="32" cy="32" r="4.5" fill="currentColor" />
      </svg>
      Arthavest
    </span>
  );
}
