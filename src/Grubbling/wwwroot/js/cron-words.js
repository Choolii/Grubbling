// Reads the few cron expressions that have plain words. Anything else gives null, and the page shows the expression as it
// is, so it never says something the cron does not mean. Pure, so the tests run it in node.

const DAY_NAMES = ["sun", "mon", "tue", "wed", "thu", "fri", "sat"];

// { every: "Every 15 minutes" }, or { at: "02:30", days: ["mon"] } with null days for every day, or null.
export function readSimpleCron(cron) {
  const fields = String(cron ?? "").trim().split(/\s+/);
  if (fields.length !== 5) {
    return null;
  }

  const [minute, hour, dayOfMonth, month, dayOfWeek] = fields;
  if (dayOfMonth !== "*" || month !== "*") {
    return null;
  }

  if (hour === "*" && dayOfWeek === "*") {
    return readInterval(minute);
  }

  return readClock(minute, hour, dayOfWeek);
}

// Only a step that divides the hour is a true interval: */45 would run at :00 and :45.
function readInterval(minute) {
  if (minute === "*") {
    return { every: "Every minute" };
  }

  const step = /^\*\/(\d+)$/.exec(minute);
  const minutes = step ? Number(step[1]) : 0;
  if (minutes < 1 || minutes >= 60 || 60 % minutes !== 0) {
    return null;
  }

  return { every: minutes === 1 ? "Every minute" : `Every ${minutes} minutes` };
}

function readClock(minute, hour, dayOfWeek) {
  if (!isWithin(minute, 59) || !isWithin(hour, 23)) {
    return null;
  }

  const at = `${hour.padStart(2, "0")}:${minute.padStart(2, "0")}`;
  if (dayOfWeek === "*") {
    return { at, days: null };
  }

  const days = readDays(dayOfWeek);
  return days ? { at, days } : null;
}

// A list of days and ranges by number, such as "1", "1-5" or "0,6". Both 0 and 7 are Sunday.
function readDays(field) {
  const days = [];
  for (const part of field.split(",")) {
    const range = /^([0-7])(?:-([0-7]))?$/.exec(part);
    if (!range) {
      return null;
    }

    const first = Number(range[1]);
    const last = Number(range[2] ?? range[1]);
    if (last < first) {
      return null;
    }

    for (let day = first; day <= last; day++) {
      days.push(DAY_NAMES[day % 7]);
    }
  }

  return days;
}

function isWithin(text, max) {
  return /^\d{1,2}$/.test(text) && Number(text) <= max;
}
