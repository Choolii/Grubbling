// Every URL here is relative (api/plan, not /api/plan). Home Assistant serves this page under a long ingress path,
// and a leading slash would point at Home Assistant itself.

export class ApiError extends Error {
  constructor(message, status, options) {
    super(message, options);
    this.name = "ApiError";
    this.status = status;
  }
}

export function getJson(path) {
  return send("GET", path);
}

// Calls without a body (activate, pause) pass no second argument.
export function postJson(path, body) {
  return send("POST", path, body);
}

export function putJson(path, body) {
  return send("PUT", path, body);
}

export function remove(path) {
  return send("DELETE", path);
}

// Some answers are plain text, such as the timeline copied as text. They are read as text, not as JSON.
export async function getText(path) {
  const response = await fetchOrExplain(path, { method: "GET", headers: {} });
  if (!response.ok) {
    const data = await readJson(response);
    throw new ApiError(errorMessage(data, response), response.status);
  }

  return response.text();
}

async function send(method, path, body) {
  const options = { method, headers: {} };
  if (body !== undefined) {
    options.headers["Content-Type"] = "application/json";
    options.body = JSON.stringify(body);
  }

  const response = await fetchOrExplain(path, options);
  const data = await readJson(response);
  if (!response.ok) {
    throw new ApiError(errorMessage(data, response), response.status);
  }

  return data;
}

// fetch only throws when the request never got an answer, such as a dropped connection.
// The original error stays attached as the cause, so the console still shows it.
async function fetchOrExplain(path, options) {
  try {
    return await fetch(path, options);
  } catch (error) {
    throw new ApiError("Could not reach Grubbling. Check the connection and try again.", 0, { cause: error });
  }
}

// Empty answers (204) and non-JSON answers, such as an error page from ingress, have no data to read.
async function readJson(response) {
  const type = response.headers.get("Content-Type") ?? "";
  if (!type.includes("json")) {
    return null;
  }

  return response.json();
}

// The API sends { "error": "..." } on failures. Anything else gets a plain message with the status code.
function errorMessage(data, response) {
  if (data && typeof data.error === "string") {
    return data.error;
  }

  return `Grubbling answered with status ${response.status}.`;
}
