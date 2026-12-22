import { getJson } from "./api.js";
import { chip, element, problemFrom, row } from "./dom.js";
import { kindLabel, kindTint } from "./labels.js";
import { formatWhen } from "./time.js";

// The Activity part of History: the newest entries of the log, the same list the Today page used to show.
const ACTIVITY_COUNT = 20;

export async function showActivity() {
  const body = document.getElementById("activity-body");
  try {
    const entries = await getJson(`api/log?limit=${ACTIVITY_COUNT}`);
    const rows = entries.length === 0
      ? [element("p", "muted", "Nothing has happened yet.")]
      : entries.map(activityRow);

    body.replaceChildren(...rows, timelineLink());
  } catch (error) {
    body.replaceChildren(problemFrom(error));
  }
}

// The Timeline is the same log as a day, with the reasons. The link goes there.
function timelineLink() {
  const link = element("a", "button timeline-link", "Open the timeline");
  link.href = "#history/timeline";
  return link;
}

function activityRow(entry) {
  const when = formatWhen(new Date(entry.timeUtc));
  return row(entry.message, when, chip(kindLabel(entry.kind), kindTint(entry.kind)));
}
