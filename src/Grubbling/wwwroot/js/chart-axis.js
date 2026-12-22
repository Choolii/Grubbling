// The time axis the price bars, the bands and the device lanes share, so a run sits right under the hours it uses.
// Positions are percentages, so the chart stays fluid.

export function percentOf(timeMs, axis) {
  const percent = ((timeMs - axis.start) / (axis.end - axis.start)) * 100;
  return Math.min(100, Math.max(0, percent));
}

export function isOnAxis(block, axis) {
  const end = block.end ?? (block.point ? block.start : axis.end);
  return block.start < axis.end && end >= axis.start;
}

export function place(node, start, end, axis) {
  node.style.left = `${percentOf(start, axis)}%`;
  node.style.width = `${percentOf(end, axis) - percentOf(start, axis)}%`;
  return node;
}
