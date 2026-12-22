// The History tab: the timeline of a day (the default), the daily reviews, and the activity list. Only the chosen part is
// on screen. Each part loads itself when it is shown.
import { showActivity } from "./activity.js";
import { fillSubTabs } from "./sub-tabs.js";
import { showReviews } from "./reviews.js";
import { showTimeline } from "./timeline.js";

const PARTS = [
  { key: "timeline", label: "Timeline", show: showTimeline },
  { key: "reviews", label: "Reviews", show: showReviews },
  { key: "activity", label: "Activity", show: showActivity }
];

export function showHistory(sub) {
  const part = PARTS.find(candidate => candidate.key === sub) ?? PARTS[0];
  const items = PARTS.map(candidate => ({ key: candidate.key, label: candidate.label, href: `#history/${candidate.key}` }));
  fillSubTabs(document.getElementById("history-tabs"), items, part.key);

  for (const candidate of PARTS) {
    document.getElementById(`history-${candidate.key}`).hidden = candidate !== part;
  }

  part.show();
}
