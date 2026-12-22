// Every time on the page is shown in the home's time zone, because that is the zone the prices and the rules use.
// Until Home Assistant names the zone, the browser's zone is used.

const DAY_MS = 24 * 60 * 60 * 1000;

let formats = makeFormats(undefined);

// An unknown zone name would make every Intl call throw, so it is checked once here.
export function setHomeZone(name) {
  const zone = name && isKnownZone(name) ? name : undefined;
  formats = makeFormats(zone);
}

// "06:30". The en-GB format always gives 24-hour times with a colon, whatever the browser's language.
export function formatClock(date) {
  return formats.clock.format(date);
}

// The hour and minute as numbers. Logic must use these, never the text above: the text depends on the browser's
// language (fi-FI writes 06.30, and some languages use other digits).
export function hourAndMinute(date) {
  const parts = formats.numbers.formatToParts(date);
  return {
    hour: Number(parts.find(part => part.type === "hour").value),
    minute: Number(parts.find(part => part.type === "minute").value)
  };
}

// A day as a sortable key, "2026-11-06", so two dates can be compared by day.
export function dayKey(date) {
  return formats.day.format(date);
}

// The moment, in milliseconds, of a local date and clock in the home's zone, such as "2026-11-06" and "07:00".
// The offset is read at the guessed moment and then again at the answer, so a time either side of a change of
// daylight saving time comes out right.
export function localToMs(date, clock) {
  const [year, month, day] = date.split("-").map(Number);
  const [hour, minute] = clock.split(":").map(Number);
  const asUtc = Date.UTC(year, month - 1, day, hour, minute);
  const guess = asUtc - offsetMs(asUtc);
  return asUtc - offsetMs(guess);
}

// How far the home's zone is ahead of UTC at one moment, in milliseconds. Read from the zone's own clock.
function offsetMs(utcMs) {
  const parts = {};
  for (const part of formats.wall.formatToParts(new Date(utcMs))) {
    parts[part.type] = Number(part.value);
  }

  const wallAsUtc = Date.UTC(parts.year, parts.month - 1, parts.day, parts.hour, parts.minute, parts.second);
  return wallAsUtc - Math.floor(utcMs / 1000) * 1000;
}

export function weekdayName(date) {
  return formats.weekday.format(date);
}

// "Mon 06:30", the way a deadline is named on the Today page.
export function weekdayAndClock(date) {
  return `${weekdayName(date)} ${formatClock(date)}`;
}

// "Tue 10 Nov 06:30", for a deadline that may be days old.
export function dayAndClock(date) {
  return `${weekdayName(date)} ${formats.dayMonth.format(date)} ${formatClock(date)}`;
}

// "06:30" for today, "tomorrow 06:30" and "yesterday 06:30" for the days either side, and "Sat 06:30" beyond that.
// "12 Nov" in the home's zone. A line that names the day of a run uses it.
export function dayAndMonth(date) {
  return formats.dayMonth.format(date);
}

export function formatWhen(date, now = new Date()) {
  const clock = formatClock(date);
  const day = dayKey(date);

  if (day === dayKey(now)) {
    return clock;
  }

  if (day === dayKey(addDays(now, 1))) {
    return `tomorrow ${clock}`;
  }

  if (day === dayKey(addDays(now, -1))) {
    return `yesterday ${clock}`;
  }

  return `${weekdayName(date)} ${clock}`;
}

function addDays(date, days) {
  return new Date(date.getTime() + days * DAY_MS);
}

function makeFormats(zone) {
  return {
    clock: new Intl.DateTimeFormat("en-GB", { timeZone: zone, hour: "2-digit", minute: "2-digit", hourCycle: "h23" }),
    numbers: new Intl.DateTimeFormat("en-GB", { timeZone: zone, hour: "numeric", minute: "numeric", hourCycle: "h23" }),
    // en-CA writes the date as 2026-11-06, which sorts and compares as text.
    day: new Intl.DateTimeFormat("en-CA", { timeZone: zone, year: "numeric", month: "2-digit", day: "2-digit" }),
    weekday: new Intl.DateTimeFormat(undefined, { timeZone: zone, weekday: "short" }),
    dayMonth: new Intl.DateTimeFormat(undefined, { timeZone: zone, day: "numeric", month: "short" }),
    // The wall clock of a moment in the zone, as numbers, for localToMs.
    wall: new Intl.DateTimeFormat("en-US", {
      timeZone: zone,
      year: "numeric",
      month: "numeric",
      day: "numeric",
      hour: "numeric",
      minute: "numeric",
      second: "numeric",
      hourCycle: "h23"
    })
  };
}

function isKnownZone(name) {
  try {
    new Intl.DateTimeFormat("en-CA", { timeZone: name });
    return true;
  } catch (error) {
    console.info(`The time zone "${name}" is not known to this browser. Using the browser's zone.`, error);
    return false;
  }
}
