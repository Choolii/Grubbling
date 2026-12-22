// The day plan's days and times are in the home's zone, so they are read into milliseconds here, the same way the prices
// are. readPeriods gives the chart the stretches the AI calls expensive or cheap.
import { localToMs } from "./time.js";

// The AI's stretches as { start, end, kind } in milliseconds. A stretch that ends at "00:00" ends at the midnight that closes its day.
export function readPeriods(periods) {
  return periods.map(period => {
    const span = spanMs(period.date, period.start, period.end);
    return { start: span.start, end: span.end, kind: period.kind };
  });
}

// A step or a stretch cannot cross midnight, so an end of "00:00" is the midnight that closes its day.
export function spanMs(date, start, end) {
  const endDate = end === "00:00" ? nextDay(date) : date;
  return { start: localToMs(date, start), end: localToMs(endDate, end) };
}

// The day after "yyyy-MM-dd", written the same way. Done in UTC, so no zone or daylight saving can move it.
export function nextDay(date) {
  const [year, month, day] = date.split("-").map(Number);
  return new Date(Date.UTC(year, month - 1, day + 1)).toISOString().slice(0, 10);
}
