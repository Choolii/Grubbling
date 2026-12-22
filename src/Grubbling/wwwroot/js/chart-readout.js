// The price under the pointer, or the one the arrow keys stepped to. With neither, the price now.
import { slotAt } from "./price-math.js";
import { clockAt, dayWord } from "./time-words.js";

// "Now 0.42 SEK/kWh", or "Tomorrow, 07:00 to 07:15: 1.71 SEK/kWh".
export function readoutText(slots, unit, nowMs, cursorMs) {
  const slot = slotAt(slots, cursorMs ?? nowMs);
  if (!slot) {
    return "Now: no price for this hour";
  }

  const price = priceText(slot.price, unit);
  if (cursorMs === null) {
    return `Now ${price}`;
  }

  const when = `${dayWord(slot.start, nowMs)}, ${clockAt(slot.start)} to ${clockAt(slot.end)}`;
  return `${when}: ${price}${slot.forecast ? ", forecast" : ""}`;
}

export function priceText(price, unit) {
  const text = price.toFixed(2);
  return unit ? `${text} ${unit}` : text;
}

// Follows the pointer and the arrow keys over the plot. show is called with the moment pointed at, or null.
export function followPointer(plot, axis, slots, show) {
  let cursor = null;
  const move = timeMs => {
    cursor = timeMs;
    show(timeMs);
  };

  plot.tabIndex = 0;
  plot.dataset.key = "plot";
  plot.setAttribute("role", "group");
  plot.setAttribute("aria-label", "Electricity prices. Use the left and right arrow keys to read each price.");

  plot.addEventListener("pointermove", event => {
    const box = plot.getBoundingClientRect();
    const timeMs = axis.start + ((event.clientX - box.left) / box.width) * (axis.end - axis.start);
    move(slotAt(slots, timeMs)?.start ?? null);
  });
  plot.addEventListener("pointerleave", () => move(null));
  plot.addEventListener("blur", () => move(null));
  plot.addEventListener("keydown", event => {
    const step = { ArrowLeft: -1, ArrowRight: 1 }[event.key];
    if (!step) {
      return;
    }

    event.preventDefault();
    const at = slots.indexOf(slotAt(slots, cursor ?? Date.now()));
    move(slots[Math.min(slots.length - 1, Math.max(0, at + step))].start);
  });
}
