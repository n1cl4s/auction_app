const http = require("node:http");
const https = require("node:https");
const fs = require("node:fs");
const path = require("node:path");

const port = Number(process.env.PORT || 5173);
const api = new URL(process.env.API_URL || "http://localhost:5000");
const root = path.join(__dirname, "public");
if (!["http:", "https:"].includes(api.protocol) || api.pathname !== "/" || api.search || api.hash) {
  throw new Error("API_URL must be an HTTP(S) origin without a path, query or fragment.");
}
const types = {
  ".html": "text/html; charset=utf-8",
  ".css": "text/css; charset=utf-8",
  ".js": "text/javascript; charset=utf-8",
  ".jpg": "image/jpeg",
  ".png": "image/png",
};

function proxy(req, res) {
  const upstream = (api.protocol === "https:" ? https : http).request(
    {
      hostname: api.hostname,
      port: api.port,
      path: req.url,
      method: req.method,
      headers: { ...req.headers, host: api.host },
      timeout: 8000,
    },
    (reply) => {
      res.writeHead(reply.statusCode, reply.headers);
      reply.pipe(res);
    },
  );
  upstream.on("timeout", () => upstream.destroy(new Error("timeout")));
  upstream.on("error", () => {
    if (res.headersSent) return res.end();
    res.writeHead(502, { "content-type": "application/json" });
    res.end(JSON.stringify({ message: "API unreachable" }));
  });
  req.pipe(upstream);
}

function serveFile(req, res) {
  let name;
  try {
    name = decodeURIComponent(req.url.split("?")[0]);
  } catch {
    res.writeHead(400);
    return res.end();
  }
  const file = path.join(root, name === "/" ? "index.html" : name);
  if (!file.startsWith(root + path.sep)) {
    res.writeHead(403);
    return res.end();
  }
  fs.readFile(file, (error, content) => {
    if (error) {
      res.writeHead(404);
      return res.end("Not found");
    }
    res.writeHead(200, { "content-type": types[path.extname(file)] || "application/octet-stream" });
    res.end(content);
  });
}

http
  .createServer((req, res) => (req.url.startsWith("/api/") ? proxy(req, res) : serveFile(req, res)))
  .listen(port, "127.0.0.1", () => console.log(`Web: http://localhost:${port} (API: ${api.origin})`));
