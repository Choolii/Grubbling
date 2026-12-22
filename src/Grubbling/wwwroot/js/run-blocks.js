// Pairs the planned turn_on and turn_off calls of each device into run blocks, so the chart can draw them.
// The plan only lists what is still to come. A turn_off with no turn_on before it means a run is already going,
// so that run started now. A turn_on with no turn_off after it runs past the end of the chart.

const TURN_ON = ".turn_on";
const TURN_OFF = ".turn_off";

// Returns one entry per device, with times in milliseconds. An end of null means the run goes on past the chart.
export function runsPerDevice(actions, nowMs) {
  const byDevice = groupByDevice(actions);
  return [...byDevice].map(([entityId, list]) => ({
    entityId,
    blocks: pairActions(list, nowMs)
  }));
}

function groupByDevice(actions) {
  const byDevice = new Map();
  for (const action of actions) {
    if (!action.entityId) {
      continue;
    }

    if (!byDevice.has(action.entityId)) {
      byDevice.set(action.entityId, []);
    }

    byDevice.get(action.entityId).push(action);
  }

  return byDevice;
}

// The actions arrive soonest first, so the pairing reads them in time order.
function pairActions(actions, nowMs) {
  const blocks = [];
  let startedAt = null;

  for (const action of actions) {
    const timeMs = Date.parse(action.atUtc);

    if (action.service.endsWith(TURN_ON)) {
      startedAt = startedAt ?? timeMs;
      continue;
    }

    if (action.service.endsWith(TURN_OFF)) {
      blocks.push({ start: startedAt ?? nowMs, end: timeMs });
      startedAt = null;
    }
  }

  if (startedAt !== null) {
    blocks.push({ start: startedAt, end: null });
  }

  return blocks;
}
