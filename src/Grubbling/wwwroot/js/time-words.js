// When a planned thing happens, in the words of the Home tab: "Today", "16:00–20:00".
import { dayAndMonth, dayKey, formatClock, localToMs, weekdayName } from "./time.js";
import { nextDay } from "./plan-marks.js";

// "Today", "Tomorrow", "Yesterday", or the weekday and date.
export function dayWord(timeMs, nowMs) {
  const day = dayKey(new Date(timeMs));
  const today = dayKey(new Date(nowMs));
  if (day === today) {
    return "Today";
  }

  if (day === nextDay(today)) {
    return "Tomorrow";
  }

  if (nextDay(day) === today) {
    return "Yesterday";
  }

  return `${weekdayName(new Date(timeMs))} ${dayAndMonth(new Date(timeMs))}`;
}

// The day in the home's zone as its first and last moment.
export function dayBounds(timeMs) {
  const day = dayKey(new Date(timeMs));
  return { start: localToMs(day, "00:00"), end: localToMs(nextDay(day), "00:00") };
}

export function clockAt(timeMs) {
  return formatClock(new Date(timeMs));
}

// "16:00–20:00", "Now–20:00", "From 05:30" for a run nothing ends, or "05:30" for a single call.
export function hoursText(item) {
  if (item.point) {
    return clockAt(item.start);
  }

  if (item.end === null) {
    return item.running ? "Running now" : `From ${clockAt(item.start)}`;
  }

  return `${item.running ? "Now" : clockAt(item.start)}–${clockAt(item.end)}`;
}

// "today 16:00 to 20:00", for a sentence or a screen reader.
export function spokenWhen(item, nowMs) {
  const day = dayWord(item.start, nowMs);
  const word = ["Today", "Tomorrow", "Yesterday"].includes(day) ? day.toLowerCase() : day;
  if (item.point) {
    return `${word} ${clockAt(item.start)}`;
  }

  if (item.end === null) {
    return item.running ? "running now" : `${word} from ${clockAt(item.start)}`;
  }

  return `${word} ${item.running ? "now" : clockAt(item.start)} to ${clockAt(item.end)}`;
}
