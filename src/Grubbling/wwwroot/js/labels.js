// Plain words for the codes the API sends. The UI never shows a raw code such as needs_info.

const STATUS_LABELS = {
  needs_info: "Needs info",
  invalid: "Invalid",
  ready: "Ready",
  active: "Active",
  paused: "Paused"
};

const STATUS_TINTS = {
  needs_info: "warning",
  invalid: "error",
  ready: "primary",
  active: "success",
  paused: "neutral"
};

const KIND_LABELS = {
  ran: "Ran",
  dry_run: "Dry run",
  skipped: "Skipped",
  failed: "Failed",
  override: "Override",
  paused: "Paused",
  plan: "Plan",
  learned: "Learned",
  agent_note: "Agent note",
  agent_notify: "Notification",
  day_plan: "Day plan",
  days_ahead: "Days ahead",
  resumed: "Resumed",
  mcp_change: "MCP change",
  chat_change: "Change from the chat",
  warning: "Warning"
};

// Only problems are coloured. Everything else in the log stays neutral, so the problems stand out.
const KIND_TINTS = {
  failed: "error",
  warning: "warning"
};

export function statusLabel(status) {
  return STATUS_LABELS[status] ?? status;
}

export function statusTint(status) {
  return STATUS_TINTS[status] ?? "neutral";
}

export function kindLabel(kind) {
  return KIND_LABELS[kind] ?? kind;
}

export function kindTint(kind) {
  return KIND_TINTS[kind] ?? "neutral";
}

// The planner's services are domain.turn_on and domain.turn_off. Any other service keeps its own name.
export function actionName(service) {
  if (service.endsWith(".turn_on")) {
    return "Turn on";
  }

  if (service.endsWith(".turn_off")) {
    return "Turn off";
  }

  return service;
}
