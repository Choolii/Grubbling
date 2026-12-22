// The act part of the agents' text: the services in plain words, the rights on the agent page, the line a run's act step shows,
// and the requests that wait on the Home card. Pure, so the pages and a node check read the same sentences. The caller sets the
// text with textContent.

const SERVICE_WORDS = {
  turn_on: "Turn on",
  turn_off: "Turn off",
  open_cover: "Open",
  close_cover: "Close",
  set_temperature: "Set temperature",
  set_hvac_mode: "Set mode"
};

const MODE_WORDS = {
  ask_first: "Always ask me first",
  act_directly: "Act directly where I allowed it (Settings → Devices), ask me first elsewhere"
};

const ACT_TOOLS = ["call_service", "pause_instruction", "resume_instruction", "disable_entity", "purge_history"];

// "turn_on" and "climate.turn_on" both read "Turn on". A name the table does not know is shown with spaces.
export function serviceWords(service) {
  const name = service.split(".").pop();
  return SERVICE_WORDS[name] ?? name.replace(/_/g, " ");
}

// "Pixel: turn on, turn off", for the rights of one device on the agent page.
export function rightWords(right, nameOf) {
  const services = right.services.map(serviceWords).join(", ");
  return `${nameOf(right.entityId)}: ${services}`;
}

// The way the agent acts, in words for the agent page.
export function modeWords(mode) {
  return MODE_WORDS[mode] ?? mode;
}

// What an act tool did, for the run page, in one line: "Did: ...", "Asked you: ...", "Refused: ...", and a few more for a test
// run, a dry run and a failure. Null for a tool that is not an act tool, or for an answer that is not JSON.
export function actStepLine(toolName, argumentsText, answerText) {
  if (!ACT_TOOLS.includes(toolName)) {
    return null;
  }

  const answer = parseObject(answerText);
  if (!answer) {
    return null;
  }

  if (answer.error) {
    return `Refused: ${answer.error}`;
  }

  if (answer.testRun) {
    return answer.wouldDo === "directly" ? "Test run: would act directly." : "Test run: would ask you first.";
  }

  const what = actWords(toolName, parseObject(argumentsText));
  if (answer.askedTheUser) {
    return `Asked you: ${what}`;
  }

  return outcomeLine(answer, what);
}

// The line for the outcome of a call that went to ServiceRunner: ran, dry run, skipped with why, or failed with why.
function outcomeLine(answer, what) {
  if (answer.outcome === "ran") {
    return `Did: ${what}`;
  }

  if (answer.outcome === "dry_run") {
    return `Would have: ${what}`;
  }

  if (answer.outcome === "failed") {
    return `Failed: ${answer.why}`;
  }

  return `Refused: ${answer.why}`;
}

// "Turn on on switch.heater", or "Pause instruction abc12345". The words of the action, as the agent asked for it.
function actWords(toolName, args) {
  if (!args) {
    return "an action";
  }

  if (toolName === "call_service") {
    return `${serviceWords(args.service ?? "")} on ${args.entityId ?? "a device"}`;
  }

  if (toolName === "disable_entity") {
    return `Disable ${args.entityId ?? "an entity"}`;
  }

  if (toolName === "purge_history") {
    return `Clear the history of ${args.entityId ?? "an entity"} older than ${args.keepDays ?? "?"} days`;
  }

  const verb = toolName === "pause_instruction" ? "Pause" : "Resume";
  return `${verb} instruction ${args.instructionId ?? ""}`.trim();
}

// The first line of a request on the Home card: "Sauna watch wants to: Sauna: set temperature to 21 °C".
export function waitingTitle(action) {
  return `${action.agentName} wants to: ${action.what}`;
}

// "expires in 23 min". At least one minute is said, so a request that is almost out of time does not read "in 0 min".
export function expiresWords(expiresUtc, now = new Date()) {
  const minutes = Math.max(1, Math.floor((Date.parse(expiresUtc) - now.getTime()) / 60000));
  return `expires in ${minutes} min`;
}

function parseObject(text) {
  try {
    const value = JSON.parse(text ?? "");
    return value !== null && typeof value === "object" && !Array.isArray(value) ? value : null;
  } catch (error) {
    // A cut text is not JSON, so the line is left out rather than guessed.
    console.info("The answer is not JSON. No act line is shown.", error);
    return null;
  }
}
