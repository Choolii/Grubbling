import { copyHomeAssistantTheme } from "./theme.js";
import { showHome } from "./today.js";
import { showAgents } from "./agents.js";
import { grubNode } from "./grub.js";
import { initInstructions, showInstructions } from "./instructions.js";
import { initTimeline } from "./timeline.js";
import { showHistory } from "./history.js";
import { initEconomy, showEconomy } from "./economy.js";
import { initSettings, showSettings } from "./settings.js";
import { showStorage } from "./storage.js";
import { refreshInstructionsBadge, refreshMessagesBadge } from "./tab-badge.js";
import { initInventoryCard } from "./inventory-card.js";
import { showMessages } from "./messages.js";
import { refreshChatList } from "./messages-list.js";

// The Home tab refreshes itself, but only while it is on screen. Electricity prices and the plan change during the day.
const REFRESH_MS = 30 * 1000;

// The main tabs. Each one has a show(sub, rest) function. sub is the part named after the tab, such as "goals" in
// #instructions/goals, and rest is whatever follows it.
const TABS = {
  home: showHome,
  // An agent's address has up to three parts after the tab, so the agents page gets them as one path.
  agents: (sub, rest) => showAgents(`${sub}/${rest}`),
  messages: showMessages,
  instructions: showInstructions,
  history: showHistory,
  economy: showEconomy,
  storage: showStorage,
  settings: showSettings
};

let currentTab = "home";

copyHomeAssistantTheme();
document.getElementById("brand-mark").append(grubNode("brand", "awake", 32));
initInstructions();
initSettings();
initInventoryCard();
initTimeline();
initEconomy();
showRoute();

window.addEventListener("hashchange", showRoute);
document.addEventListener("visibilitychange", refreshIfVisible);
setInterval(refreshIfVisible, REFRESH_MS);

// The tabs are plain links, so the browser's back button moves between them and the sub-views.
function showRoute() {
  // The agents used to live under Settings. replace keeps Back from landing on the old address and bouncing again.
  const oldAgents = /^#settings\/agents(?=\/|$)/;
  if (oldAgents.test(location.hash)) {
    location.replace(location.hash.replace(oldAgents, "#agents"));
    return;
  }

  const route = routeFromHash(location.hash);
  currentTab = route.tab;

  for (const tab of Object.keys(TABS)) {
    document.getElementById(`view-${tab}`).hidden = tab !== route.tab;
    const link = document.querySelector(`[data-view="${tab}"]`);
    if (tab === route.tab) {
      link.setAttribute("aria-current", "page");
      scrollTabIntoView(link);
    } else {
      link.removeAttribute("aria-current");
    }
  }

  TABS[route.tab](route.sub, route.rest);
  refreshInstructionsBadge();
  refreshMessagesBadge();
}

// On a phone the tabs scroll sideways, and the current one must be in sight. Only the row moves, never the page.
function scrollTabIntoView(link) {
  const row = link.parentElement;
  const still = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  row.scrollTo({ left: link.offsetLeft - (row.clientWidth - link.offsetWidth) / 2, behavior: still ? "auto" : "smooth" });
}

// "#history/reviews" is { tab: "history", sub: "reviews", rest: "" }. Anything unknown goes to Home. Hashes from before
// the four tabs still lead to the right place.
function routeFromHash(hash) {
  // The third part is all the rest of the hash, slashes and all, so an agent's run (agents/<id>/runs/<runId>) keeps its path.
  const [, tab = "", sub = "", rest = ""] = hash.match(/^#?([^/]*)\/?([^/]*)\/?(.*)$/);

  if (tab === "today") {
    return { tab: "home", sub: "", rest: "" };
  }

  if (tab === "timeline") {
    return { tab: "history", sub: "timeline", rest: "" };
  }

  // The old #settings/<entity id> named one device. Entity ids always have a dot, so this is told apart from a page name.
  if (tab === "settings" && sub.includes(".")) {
    return { tab, sub: "devices", rest: sub };
  }

  if (!Object.hasOwn(TABS, tab)) {
    return { tab: "home", sub: "", rest: "" };
  }

  return { tab, sub, rest };
}

function refreshIfVisible() {
  if (document.visibilityState !== "visible") {
    return;
  }

  if (currentTab === "home") {
    showHome();
  }

  if (currentTab === "messages") {
    refreshChatList();
  }

  refreshInstructionsBadge();
  refreshMessagesBadge();
}
