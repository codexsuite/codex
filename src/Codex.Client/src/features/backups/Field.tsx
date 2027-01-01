import type { ReactNode } from 'react';

export const panel = 'flex min-w-0 flex-col gap-3 rounded-lg border border-border bg-surface p-4';
export const columns = 'grid grid-cols-1 items-start gap-x-4 gap-y-3 sm:grid-cols-2';

export const hintId = (id: string) => `${id}-hint`;

// A label over its control, with the hint under it. A control with a hint names it in aria-describedby (hintId).
export function Field({
  id,
  label,
  hint,
  className = '',
  children,
}: {
  id: string;
  label: string;
  hint?: ReactNode;
  className?: string;
  children: ReactNode;
}) {
  return (
    <div className={`flex min-w-0 flex-col gap-1 ${className}`}>
      <label htmlFor={id} className="text-sm font-medium">
        {label}
      </label>
      {children}
      {hint !== undefined && (
        <span id={hintId(id)} className="text-xs text-muted [overflow-wrap:anywhere]">
          {hint}
        </span>
      )}
    </div>
  );
}
