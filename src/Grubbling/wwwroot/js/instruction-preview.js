import { getJson, postJson } from "./api.js";
import { element } from "./dom.js";
import { actionButton, pathOf, runAction } from "./instruction-actions.js";
import { dayAndClock } from "./time.js";

export function previewButton(context) {
  const instruction = context.instruction;
  const label = instruction.previewOnly ? "Resume preview" : "Start preview";
  return actionButton(context, label, "button button-filled", clicked => {
    runAction(context, clicked, () => postJson(pathOf(instruction, "preview")));
  });
}

export function goLiveButton(context) {
  return actionButton(context, "Go live", "button button-filled", clicked => {
    runAction(context, clicked, () => postJson(pathOf(context.instruction, "go-live")));
  });
}

export async function previewLines(instruction) {
  if (instruction.automationFlag) {
    return [];
  }

  const id = encodeURIComponent(instruction.id);
  const started = Date.parse(instruction.activatedUtc);
  const items = instruction.rule
    ? await rulePreview(id, started)
    : await goalPreview(id, started);

  if (items.length === 0) {
    const waiting = instruction.rule ? "Waiting for first trigger." : "Waiting for first planned action.";
    return [element("p", "muted", waiting)];
  }

  return items.map(item => element("p", "detail-line", `${dayAndClock(new Date(item.time))} · ${item.text}`));
}

async function rulePreview(id, started) {
  const runs = await getJson(`api/rule-runs?instructionId=${id}`);
  return runs.filter(run => run.dryRun && Date.parse(run.firedUtc) >= started).slice(0, 5).map(run => ({
    time: run.firedUtc,
    text: ruleResult(run)
  }));
}

function ruleResult(run) {
  if (run.blockedBy) {
    return `Blocked. ${run.blockedBy}.`;
  }

  if (run.missed) {
    return "Home Assistant missed the scheduled trigger.";
  }

  const calls = run.actions.map(action => action.entityId ? `${action.service} on ${action.entityId}` : action.service);
  return `Would call ${calls.join(", ")}.`;
}

async function goalPreview(id, started) {
  const entries = await getJson(`api/log?instructionId=${id}`);
  const outcomes = ["dry_run", "skipped", "override"];
  return entries.filter(entry => outcomes.includes(entry.kind) && Date.parse(entry.timeUtc) >= started)
    .slice(0, 5)
    .map(entry => ({ time: entry.timeUtc, text: entry.message }));
}
