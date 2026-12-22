import { getJson } from "./api.js";
import { element, problemFrom, row } from "./dom.js";

// The About and safety page of Settings. It only reads: nothing here can change the dry run switch, which is set in the
// add-on options, so the page says where to change it.
export async function showAboutSettings() {
  const body = document.getElementById("about-body");
  try {
    const status = await getJson("api/status");
    body.replaceChildren(...aboutNodes(status));
  } catch (error) {
    body.replaceChildren(problemFrom(error));
  }
}

// The line under About and safety in the Settings index: dry run on or off, and the version.
export async function aboutStatus() {
  const status = await getJson("api/status");
  return `${dryRunTitle(status.dryRun)} · ${status.version}`;
}

function aboutNodes(status) {
  const link = element("a", "button timeline-link", "Open the timeline");
  link.href = "#history/timeline";

  return [
    row(dryRunTitle(status.dryRun), dryRunDetail(status.dryRun)),
    row("Version", status.version),
    row("Data kept", "The log and the timeline keep 14 days. Daily reviews keep 14 days too, then fold into a week summary."),
    link
  ];
}

function dryRunTitle(dryRun) {
  return dryRun ? "Dry run on" : "Dry run off";
}

function dryRunDetail(dryRun) {
  const effect = dryRun ? "Grubbling does not switch devices." : "Grubbling switches devices.";
  return `${effect} Change it in the add-on's Configuration in Home Assistant, then restart the add-on.`;
}
