const { test, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { api } = require("../public/api.js");

const originalFetch = globalThis.fetch;
afterEach(() => { globalThis.fetch = originalFetch; });

test("obtains a fresh CSRF token for each unsafe request", async () => {
  const calls = [];
  globalThis.fetch = async (url, options) => {
    calls.push({ url, ...options });
    if (url === "/api/auth/csrf") {
      return Response.json({ token: `token-${calls.length}` });
    }
    return new Response(null, { status: 204 });
  };

  await api("POST", "/api/auth/login", { email: "example@example.test", password: "example" });
  await api("DELETE", "/api/auth/login");

  assert.deepEqual(calls.map((call) => call.url), [
    "/api/auth/csrf", "/api/auth/login", "/api/auth/csrf", "/api/auth/login",
  ]);
  assert.equal(calls[1].headers["X-CSRF-TOKEN"], "token-1");
  assert.equal(calls[3].headers["X-CSRF-TOKEN"], "token-3");
  assert.equal(calls[1].headers["Content-Type"], "application/json");
  assert.deepEqual(JSON.parse(calls[1].body), { email: "example@example.test", password: "example" });
});

test("uploads the original image as binary with its content type", async () => {
  const calls = [];
  globalThis.fetch = async (url, options) => {
    calls.push({ url, ...options });
    return url === "/api/auth/csrf" ? Response.json({ token: "upload-token" }) : Response.json({ id: 1 }, { status: 201 });
  };
  const image = new File(["image bytes"], "car.png", { type: "image/png" });

  await api("POST", "/api/auctions/1/images", image);

  assert.equal(calls[1].headers["X-CSRF-TOKEN"], "upload-token");
  assert.equal(calls[1].headers["Content-Type"], "image/png");
  assert.equal(calls[1].body, image);
});

test("surfaces API errors and does not send an unsafe request without a token", async () => {
  const calls = [];
  globalThis.fetch = async (url) => {
    calls.push(url);
    return Response.json({ message: "Token unavailable" }, { status: 500 });
  };
  await assert.rejects(api("POST", "/api/users", {}), /Token unavailable/);
  assert.deepEqual(calls, ["/api/auth/csrf"]);

  globalThis.fetch = async () => Response.json({ message: "Auction is already sold." }, { status: 409 });
  await assert.rejects(api("GET", "/api/auctions/1"), (error) =>
    error.status === 409 && error.message === "Auction is already sold.");
});
