import { useEffect, useState } from 'react';

type Done = (pick: (() => HTMLElement | null) | null) => void;

// A busy button is off, which drops focus on the page. Call the returned function when an action starts, and what it
// returns when the answer is in: focus then moves to `pick()`, once the answer is shown, unless the person put it
// somewhere else meanwhile. A null `pick` only stops watching.
export function useFocusWhenDone(): () => Done {
  const [move, setMove] = useState<{ run: () => void } | null>(null);

  useEffect(() => move?.run(), [move]);

  return () => {
    const from = document.activeElement;
    let elsewhere = false;
    const moved = (event: Event) => {
      if (event.target !== from) elsewhere = true;
    };
    document.addEventListener('focusin', moved);
    document.addEventListener('pointerdown', moved);
    return (pick) => {
      document.removeEventListener('focusin', moved);
      document.removeEventListener('pointerdown', moved);
      if (pick === null) return;
      setMove({
        run: () => {
          if (!elsewhere) pick()?.focus();
        },
      });
    };
  };
}
