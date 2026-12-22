// The crew on Home: the Day plan and the Daily review, then the user's own agents, each with a line about what it is doing.
// The row is hidden while there are no agents to show.
import { getJson } from "./api.js";
import { loadAgents, loadBuiltInAgents, loadSuggestions, loadWaitingActions } from "./agent-api.js";
import { agentState, builtInState, isAsking } from "./crew-state.js";
import { element } from "./dom.js";
import { grubNode, kindOf } from "./grub.js";
import { swap } from "./keep-focus.js";
import { runWhen } from "./agent-text.js";

const BUILT_IN = ["Plan", "Review"];

// True while the plan the user asked for is being made.
let planning = false;
let read = null;

export function setPlanning(value) {
  planning = value;
  draw();
}

// A call that fails leaves that part out of the row. The reason goes to the console.
export async function showCrew() {
  const optional = (promise, fallback) => promise.catch(error => {
    console.error(error);
    return fallback;
  });

  const [builtIn, agents, waiting, suggestions, attention] = await Promise.all([
    optional(loadBuiltInAgents(), []),
    optional(loadAgents(), []),
    optional(loadWaitingActions(), []),
    optional(loadSuggestions(), []),
    optional(getJson("api/attention"), { questions: [] })
  ]);

  read = { builtIn, agents, waiting, suggestions, questions: attention.questions };
  draw();
}

function draw() {
  const section = document.getElementById("home-crew");
  if (!read) {
    return;
  }

  const members = [
    ...read.builtIn.filter(entry => BUILT_IN.includes(entry.job)).map(builtInMember),
    ...read.agents.map(agentMember)
  ];
  section.hidden = members.length === 0;
  swap(document.getElementById("home-crew-list"), members.map(memberNode));
}

function builtInMember(entry) {
  return {
    name: entry.name,
    href: `#agents/built-in/${encodeURIComponent(entry.job)}`,
    kind: kindOf({ job: entry.job }),
    ...builtInState(entry, planning, whenText)
  };
}

function agentMember(view) {
  return {
    name: view.agent.name,
    href: `#agents/${encodeURIComponent(view.agent.id)}`,
    kind: kindOf({ name: view.agent.name }),
    ...agentState(view, isAsking(view.agent, read), whenText)
  };
}

function whenText(utc) {
  return runWhen(new Date(utc));
}

function memberNode(member) {
  const item = element("li", `home-crew-member home-crew-${member.mood}`);
  const link = element("a", "home-crew-link");
  link.href = member.href;
  link.dataset.key = member.href;

  const stand = element("span", "home-crew-stand");
  const grub = grubNode(member.kind, member.mood, 56);
  grub.classList.toggle("grub-busy", member.mood === "think");
  stand.append(grub);

  const words = element("span", "home-crew-words");
  words.append(element("span", "home-crew-name", member.name), element("span", "home-crew-line", member.line));
  link.append(stand, words);
  item.append(link);
  return item;
}
