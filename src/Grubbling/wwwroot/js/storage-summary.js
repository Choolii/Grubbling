import { element } from "./dom.js";

const SVG_NS = "http://www.w3.org/2000/svg";

// The summary at the top of the storage page: the disk, the writes per day, InfluxDB, the trend of the disk, and the
// entities the home needs that the recorder does not keep.
export function summaryPanel(summary) {
  const panel = element("div", "storage-summary");
  panel.append(figuresOf(summary));
  panel.append(trendOf(summary.trend));

  const missing = notRecordedOf(summary.notRecorded);
  if (missing) {
    panel.append(missing);
  }

  return panel;
}

// The numbers in a row, and a notice for each part that could not be read.
function figuresOf(summary) {
  const block = element("div");
  const figures = element("div", "storage-figures");
  const disk = figure("Disk", diskText(summary.disk));
  if (summary.disk) {
    disk.append(meterOf(summary.disk.usedPercent));
  }

  figures.append(disk);
  figures.append(figure("Recorder", summary.recorderError ? "not readable" : `${summary.recorderWritesPerDay} rows a day`));

  if (summary.influx) {
    figures.append(figure("InfluxDB", summary.influx.error ? "not readable" : `${summary.influx.pointsPerDay} points a day`));
  }

  block.append(figures);

  if (summary.recorderError) {
    block.append(element("p", "notice notice-error", summary.recorderError));
  }

  if (summary.influx?.error) {
    block.append(element("p", "notice notice-error", summary.influx.error));
  }

  if (summary.influx?.keepsForever) {
    block.append(element("p", "notice notice-warning", `InfluxDB keeps its data for ever (${summary.influx.retention}), so it only grows.`));
  }

  return block;
}

function diskText(disk) {
  if (!disk) {
    return "not readable";
  }

  return `${disk.usedPercent}% used, ${disk.freeGb} GB free`;
}

// The disk's used share as a bar. The figure above it says the number.
function meterOf(percent) {
  const meter = element("div", "storage-meter");
  meter.style.setProperty("--share", `${percent}%`);
  return meter;
}

function figure(label, text) {
  const node = element("div", "storage-figure");
  node.append(element("div", "muted", label), element("div", "storage-figure-value", text));
  return node;
}

// The disk's used share per day, oldest first. It needs two readings to be a line.
function trendOf(trend) {
  const points = trend.filter(reading => reading.usedPercent !== null);
  if (points.length < 2) {
    return element("p", "muted", "The trend fills in from tomorrow, one reading a day.");
  }

  const block = element("div", "storage-trend");
  const first = points[0].usedPercent;
  const last = points[points.length - 1].usedPercent;
  block.append(element("div", "muted", `Disk used per day, from ${first}% to ${last}%`));
  block.append(sparkline(points));
  return block;
}

// A plain line in an SVG. It is scaled from the lowest to the highest reading, so a small change still shows, and the
// numbers are written beside it.
function sparkline(points) {
  const width = 300;
  const height = 60;
  const values = points.map(point => point.usedPercent);
  const low = Math.min(...values);
  const span = Math.max(...values) - low || 1;

  const coordinates = [];
  for (let index = 0; index < points.length; index++) {
    const x = (index / (points.length - 1)) * width;
    const y = height - ((points[index].usedPercent - low) / span) * height;
    coordinates.push(`${x.toFixed(1)},${y.toFixed(1)}`);
  }

  const svg = document.createElementNS(SVG_NS, "svg");
  svg.setAttribute("class", "sparkline");
  svg.setAttribute("viewBox", `0 0 ${width} ${height}`);
  svg.setAttribute("preserveAspectRatio", "none");
  svg.setAttribute("role", "img");
  svg.setAttribute("aria-label", "Disk used per day");

  const area = document.createElementNS(SVG_NS, "polygon");
  area.setAttribute("points", [`0,${height}`, ...coordinates, `${width},${height}`].join(" "));

  const line = document.createElementNS(SVG_NS, "polyline");
  line.setAttribute("points", coordinates.join(" "));
  svg.append(area, line);
  return svg;
}

// Null when the recorder's history could not be read, so nothing is known. The summary's error already says why.
function notRecordedOf(missing) {
  if (missing === null) {
    return null;
  }

  if (missing.length === 0) {
    return element("p", "muted", "Every entity the home needs is recorded.");
  }

  const box = element("div", "notice notice-warning");
  box.append(element("strong", "", "Needed but not recorded"));
  box.append(element("p", "", "Grubbling's reviews and checks need their history."));

  const list = element("ul", "storage-missing");
  for (const item of missing) {
    list.append(element("li", "", `${item.entityId}: ${item.neededBy}`));
  }

  box.append(list);
  return box;
}
