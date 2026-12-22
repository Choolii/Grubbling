// The sums behind the price chart: the slots, the scale, the averages and the gridlines. Pure, so they can be tested.
// Times are in milliseconds, so a day with 23 or 25 hours needs no special care.

const HOUR_MS = 60 * 60 * 1000;

// A day's average is only shown when this much of the day has a price. A day starts and ends in one of 23 to 25 hours.
const WHOLE_DAY_MS = 20 * HOUR_MS;

// The API sends times as text. The chart works in milliseconds, which are easy to compare and to place.
export function readSlots(rawSlots, forecast = false) {
  return rawSlots.map(slot => ({
    start: Date.parse(slot.startUtc),
    end: Date.parse(slot.endUtc),
    price: slot.price,
    forecast
  }));
}

// The published prices, and after them the forecast. A forecast for hours that are published is left out.
export function mergeSlots(published, forecast) {
  const publishedEnd = Math.max(...published.map(slot => slot.end));
  const later = published.length === 0 ? forecast : forecast.filter(slot => slot.start >= publishedEnd);
  return [...published, ...later].sort((a, b) => a.start - b.start);
}

// The slot that holds a moment, or null when no price covers it.
export function slotAt(slots, timeMs) {
  return slots.find(slot => slot.start <= timeMs && timeMs < slot.end) ?? null;
}

// The average price from start to end, weighted by time. covered says how much of the stretch had a price, and the two
// flags where the prices came from.
export function averageBetween(slots, start, end) {
  let sum = 0;
  let covered = 0;
  let published = false;
  let forecast = false;

  for (const slot of slots) {
    const overlap = Math.min(end, slot.end) - Math.max(start, slot.start);
    if (overlap <= 0) {
      continue;
    }

    sum += slot.price * overlap;
    covered += overlap;
    published ||= !slot.forecast;
    forecast ||= slot.forecast;
  }

  return { price: covered > 0 ? sum / covered : null, covered, published, forecast };
}

// The price in a block's hours beside the price of its whole day. Null when a price is missing for either.
export function compareWithDay(slots, block, day) {
  const during = averageBetween(slots, block.start, block.end);
  const whole = averageBetween(slots, day.start, day.end);
  if (during.covered < block.end - block.start || whole.covered < WHOLE_DAY_MS) {
    return null;
  }

  return { during: during.price, whole: whole.price, basis: basisText(during) };
}

function basisText({ published, forecast }) {
  if (published && forecast) {
    return "From published prices and the forecast";
  }

  return forecast ? "From the forecast" : "From published prices";
}

// Bars start from zero. When prices go below zero, the scale goes down to the lowest price, so those bars still show.
export function priceScale(slots) {
  const prices = slots.map(slot => slot.price);
  const low = Math.min(0, ...prices);
  const high = Math.max(0, ...prices);
  return { low, high: high === low ? low + 1 : high };
}

// Where a price sits between the bottom (0) and the top (100) of the chart.
export function heightOf(price, scale) {
  return ((price - scale.low) / (scale.high - scale.low)) * 100;
}

// Round prices for two to four gridlines, such as 0.5, 1, 1.5. Zero is left out, because it is the baseline, and it
// gets its own line when prices go below it.
export function gridValues(scale) {
  const step = roundStep((scale.high - scale.low) / 4);
  const values = [];
  for (let i = Math.ceil(scale.low / step); i * step < scale.high; i++) {
    if (i !== 0) {
      values.push(Number((i * step).toPrecision(12)));
    }
  }

  return values;
}

function roundStep(rough) {
  const power = 10 ** Math.floor(Math.log10(rough));
  const factor = [1, 2, 2.5, 5, 10].find(candidate => candidate * power >= rough);
  return factor * power;
}
