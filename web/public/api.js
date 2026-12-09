async function api(method, url, body) {
  const headers = {};
  if (!["GET", "HEAD"].includes(method)) {
    const csrf = await api("GET", "/api/auth/csrf");
    if (!csrf?.token) throw new Error("The API did not return a CSRF token.");
    headers["X-CSRF-TOKEN"] = csrf.token;
  }
  if (body instanceof File) headers["Content-Type"] = body.type;
  else if (body !== undefined) headers["Content-Type"] = "application/json";
  let response;
  try {
    response = await fetch(url, {
      method,
      headers,
      body: body instanceof File ? body : body === undefined ? undefined : JSON.stringify(body),
    });
  } catch {
    throw new Error("Could not reach the server. Check that the API is running.");
  }
  const text = await response.text();
  let data = null;
  if (text && response.headers.get("content-type")?.includes("json")) {
    try {
      data = JSON.parse(text);
    } catch {
      throw new Error(`The API returned invalid JSON (HTTP ${response.status}).`);
    }
  }
  if (!response.ok) {
    const fallback = {
      400: "The request was not accepted.",
      401: "Please log in to continue.",
      403: "You do not have permission to do that.",
      404: "The requested item was not found.",
      409: "The request conflicts with the current state.",
      413: "The image exceeds the 5 MB limit.",
      415: "Only PNG and JPEG images are supported.",
      429: "Too many login attempts. Please wait before trying again.",
      502: "The auction API is unavailable.",
    }[response.status] || `Request failed (HTTP ${response.status}).`;
    throw Object.assign(new Error(data?.message || data?.title || fallback), { status: response.status });
  }
  return data;
}

if (typeof module !== "undefined") module.exports = { api };
