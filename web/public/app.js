const view = document.getElementById("view");
const nav = document.getElementById("nav");
let me = null;
let isAdmin = false;
let renderId = 0;

function el(tag, props = {}, ...children) {
  const node = Object.assign(document.createElement(tag), props);
  node.append(...children.filter((child) => child !== null && child !== false && child !== undefined));
  return node;
}

const money = (amount) => `${Number(amount).toLocaleString("en-GB")} kr`;
const dateTime = (value) => new Date(value).toLocaleString("en-GB", { dateStyle: "medium", timeStyle: "short" });
const auctionStatus = (auction) => auction.ended ? "closed"
  : auction.startTime && new Date(auction.startTime) > new Date() ? "upcoming" : "active";

function field(label, props = {}) {
  return el("label", {}, label, el("input", props));
}

function selectField(label, name, options, value = "") {
  return el("label", {}, label, el("select", { name, value }, ...options.map(([key, text]) =>
    el("option", { value: key, textContent: text, selected: key === value }))));
}

function form(fields, buttonText, submit) {
  const error = el("p", { className: "error", role: "alert" });
  const button = el("button", { type: "submit", textContent: buttonText });
  const node = el("form", {}, ...fields, error, button);
  node.addEventListener("submit", async (event) => {
    event.preventDefault();
    error.textContent = "";
    button.disabled = true;
    try {
      await submit(Object.fromEntries(new FormData(node)));
    } catch (problem) {
      error.textContent = problem.message;
      if (problem.status === 401 && me) {
        me = null;
        isAdmin = false;
        drawNav();
      }
    } finally {
      button.disabled = false;
    }
  });
  return node;
}

let toastTimer;
function toast(message) {
  const box = document.getElementById("toast");
  box.textContent = message;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { box.textContent = ""; }, 5000);
}

async function checkAdmin() {
  try {
    await api("GET", "/api/auth/admin");
    isAdmin = true;
  } catch (problem) {
    if (problem.status !== 403) throw problem;
    isAdmin = false;
  }
}

function drawNav() {
  if (!me) {
    nav.replaceChildren(el("a", { href: "#/login", textContent: "Log in" }),
      el("a", { href: "#/register", textContent: "Register" }));
    return;
  }
  const logout = el("button", { type: "button", textContent: "Log out", title: `Logged in as ${me.email}` });
  logout.addEventListener("click", async () => {
    try {
      await api("DELETE", "/api/auth/login");
      me = null;
      isAdmin = false;
      drawNav();
      toast("You are logged out.");
      location.hash = "#/";
      await render();
    } catch (problem) {
      toast(problem.message);
    }
  });
  nav.replaceChildren(...[
    el("a", { href: "#/mine", textContent: "My auctions" }),
    el("a", { href: "#/bids", textContent: "My bids" }),
    isAdmin ? el("a", { href: "#/admin", textContent: "Admin" }) : null,
    logout,
  ].filter(Boolean));
}

async function enrichAuction(summary) {
  const [detail, images] = await Promise.all([
    api("GET", `/api/auctions/${summary.id}`),
    api("GET", `/api/auctions/${summary.id}/images`),
  ]);
  return { ...summary, ...detail, images };
}

async function loadAuctions(url) {
  const summaries = await api("GET", url);
  return Promise.all(summaries.map(enrichAuction));
}

function photo(auction) {
  const image = auction.images[0];
  return image
    ? el("img", { className: "photo", src: `/api/auctions/${auction.id}/images/${image.id}`, alt: auction.name, loading: "lazy" })
    : el("div", { className: "photo", textContent: "No image" });
}

function cards(auctions) {
  if (!auctions.length) return el("p", { className: "muted", textContent: "No auctions found." });
  return el("ul", { className: "grid" }, ...auctions.map((auction) => {
    const status = auctionStatus(auction);
    const timeLabel = status === "upcoming" ? "Starts"
      : auction.ended && new Date(auction.endTime) > new Date() ? "Scheduled end" : auction.ended ? "Ended" : "Ends";
    const time = status === "upcoming" ? auction.startTime : auction.endTime;
    return el("li", { className: "card" }, el("a", { href: `#/auction/${auction.id}` },
      el("div", { className: "frame" }, photo(auction),
        el("span", { className: `status status--${status}`, textContent: status })),
      el("div", { className: "card-body" },
        el("h3", { textContent: auction.name }),
        el("div", { className: "row" },
          el("span", {}, el("span", { className: "label", textContent: auction.currentPrice === null ? "Starting price" : "Highest bid" }),
            el("span", { className: "value", textContent: money(auction.currentPrice === null ? auction.startingPrice : auction.currentPrice) })),
          el("span", {}, el("span", { className: "label", textContent: timeLabel }),
            el("span", { className: "card-time", textContent: dateTime(time) }))))));
  }));
}

function browsePage() {
  const results = el("div", { ariaLive: "polite" }, el("p", { textContent: "Loading auctions..." }));
  let requestId = 0;
  const filters = form([
    field("Search name or model", { name: "search", type: "search", placeholder: "e.g. Volvo" }),
    field("Transmission", { name: "transmission", maxLength: 50 }),
    field("Fuel type", { name: "fuelType", maxLength: 50 }),
    field("Maximum price (kr)", { name: "maxPrice", type: "number", min: 0, step: "0.01" }),
    selectField("Status", "status", [["", "All"], ["upcoming", "Upcoming"], ["active", "Active"], ["closed", "Closed"]]),
    selectField("Sort by", "sort", [["endtime", "End time"], ["price", "Price"], ["name", "Name"], ["year", "Year"], ["mileage", "Mileage"]]),
    selectField("Order", "order", [["asc", "Ascending"], ["desc", "Descending"]]),
  ], "Search", async (values) => {
    const current = ++requestId;
    const { status, ...query } = values;
    const params = new URLSearchParams(Object.entries(query).filter(([, value]) => value !== ""));
    results.replaceChildren(el("p", { textContent: "Loading auctions..." }));
    try {
      const auctions = await loadAuctions(`/api/auctions?${params}`);
      if (current === requestId) results.replaceChildren(cards(status ? auctions.filter((auction) => auctionStatus(auction) === status) : auctions));
    } catch (problem) {
      if (current === requestId) results.replaceChildren();
      throw problem;
    }
  });
  filters.className = "filter-form";
  loadAuctions("/api/auctions?sort=endtime").then((auctions) => {
    if (requestId === 0) results.replaceChildren(cards(auctions));
  }).catch((problem) => {
    if (requestId === 0) results.replaceChildren(el("p", { className: "error", textContent: problem.message }));
  });
  return [
    el("section", { className: "browse-intro" },
      el("p", { className: "eyebrow", textContent: "Car Auctions" }),
      el("h1", { textContent: "Find your next drive." }),
      el("p", { textContent: "Explore cars, follow the bidding and find the one for you." })),
    el("section", { className: "filters", ariaLabel: "Search auctions" },
      el("div", { className: "filters-heading" },
        el("h2", { textContent: "Find a car" }),
        el("p", { textContent: "Search and filter the current listings." })),
      filters),
    el("div", { className: "list-head" },
      el("div", {}, el("p", { className: "eyebrow", textContent: "Explore the collection" }),
        el("h2", { textContent: "Auctions" }))),
    results,
  ];
}

async function myAuctionsPage(bidded) {
  const title = bidded ? "My bids" : "My auctions";
  if (!me) return [el("h1", { textContent: title }), el("p", {}, el("a", { href: "#/login", textContent: "Log in" }), " to continue.")];
  return [el("h1", { textContent: title }), cards(await loadAuctions(`/api/auctions/${bidded ? "bidded" : "mine"}`))];
}

function bidArea(auction) {
  const status = auctionStatus(auction);
  if (status === "closed") {
    return el("p", { textContent: auction.winnerId === null ? "This auction ended without a winner."
      : auction.winnerId === me?.id ? "You won this auction." : `Winner: user ${auction.winnerId}.` });
  }
  if (status === "upcoming") return el("p", { textContent: `Bidding starts ${dateTime(auction.startTime)}.` });
  if (!me) return el("p", {}, el("a", { href: "#/login", textContent: "Log in" }), " to bid or buy.");
  if (auction.sellerId === me.id) return el("p", { textContent: "You cannot bid on or buy your own auction." });
  const minimum = auction.currentPrice === null ? auction.startingPrice : auction.currentPrice + 1000;
  const bid = form([
    field(`Your bid (kr). Minimum: ${money(minimum)}`, { name: "amount", type: "number", min: minimum, max: 9999999999, step: 1, required: true }),
  ], "Place bid", async ({ amount }) => {
    await api("POST", `/api/auctions/${auction.id}/bids`, { amount: Number(amount) });
    toast("Your bid was placed.");
    await render();
  });
  const canBuy = auction.buyNowPrice !== null && (auction.currentPrice === null || auction.currentPrice < auction.buyNowPrice);
  const buy = canBuy ? form([], `Buy now for ${money(auction.buyNowPrice)}`, async () => {
    if (!confirm(`Buy this auction for ${money(auction.buyNowPrice)}?`)) return;
    await api("POST", `/api/auctions/${auction.id}/buy-now`);
    toast("Purchase completed.");
    await render();
  }) : null;
  return el("div", { className: "actions" }, bid, buy);
}

async function detailPage(id) {
  const [summaries, detail, images] = await Promise.all([
    api("GET", "/api/auctions"),
    api("GET", `/api/auctions/${id}`),
    api("GET", `/api/auctions/${id}/images`),
  ]);
  const summary = summaries.find((item) => item.id === Number(id));
  if (!summary) throw new Error("Auction details are unavailable. Please try again.");
  const auction = { ...summary, ...detail, images };
  const rows = auction.bids.map((bid) => el("tr", {},
    el("td", { textContent: money(bid.amount) }),
    el("td", { textContent: bid.buyerId === me?.id ? "You" : `User ${bid.buyerId}` }),
    el("td", { textContent: dateTime(bid.time) })));
  const refresh = el("button", { type: "button", className: "secondary", textContent: "Refresh auction" });
  refresh.addEventListener("click", render);
  const upload = me?.id === auction.sellerId ? form([
    field("Upload PNG or JPEG (maximum 5 MB)", { name: "image", type: "file", accept: "image/png,image/jpeg", required: true }),
  ], "Upload image", async ({ image }) => {
    if (!["image/png", "image/jpeg"].includes(image.type)) throw new Error("Choose a PNG or JPEG image.");
    if (image.size > 5 * 1024 * 1024) throw new Error("The image exceeds the 5 MB limit.");
    await api("POST", `/api/auctions/${id}/images`, image);
    toast("Image uploaded.");
    await render();
  }) : null;
  const details = [
    ["Model", auction.carModel], ["Year", auction.modelYear], ["Mileage (km)", auction.mileageKm],
    ["Transmission", auction.transmission], ["Fuel", auction.fuelType], ["Color", auction.color],
    ["Description", auction.description],
  ].filter(([, value]) => value !== null && value !== "");
  return [
    el("p", {}, el("a", { href: "#/", textContent: "All auctions" })),
    el("h1", { textContent: auction.name }),
    el("div", { className: "detail" },
      el("div", {}, photo(auction), images.length > 1 ? el("div", { className: "image-gallery" },
        ...images.slice(1).map((image) => el("img", { src: `/api/auctions/${id}/images/${image.id}`, alt: `${auction.name} image` }))) : null,
      upload),
      el("div", { className: "panel" },
        el("p", { className: "label", textContent: `Status: ${auctionStatus(auction)}` }),
        el("p", { className: "price", textContent: auction.currentPrice === null ? `Starting at ${money(auction.startingPrice)}` : money(auction.currentPrice) }),
        auction.buyNowPrice === null ? null : el("p", { textContent: `Buy now: ${money(auction.buyNowPrice)}` }),
        auction.startTime ? el("p", { textContent: `Starts: ${dateTime(auction.startTime)}` }) : null,
        el("p", { textContent: `${auction.ended && new Date(auction.endTime) > new Date() ? "Scheduled end" : "Ends"}: ${dateTime(auction.endTime)}` }),
        bidArea(auction))),
    el("h2", { textContent: "Car details" }),
    details.length ? el("dl", {}, ...details.flatMap(([label, value]) => [el("dt", { textContent: label }), el("dd", { textContent: String(value) })]))
      : el("p", { textContent: "No additional details." }),
    el("h2", { textContent: "Bid history" }),
    rows.length ? el("table", {}, el("thead", {}, el("tr", {}, ...["Bid", "Bidder", "Time"].map((text) => el("th", { scope: "col", textContent: text })))),
      el("tbody", {}, ...rows)) : el("p", { textContent: "No bids yet." }),
    el("p", {}, refresh),
  ];
}

function authPage(register) {
  return [el("div", { className: "narrow" }, el("h1", { textContent: register ? "Register" : "Log in" }),
    form([
      field("Email", { name: "email", type: "email", autocomplete: "email", required: true }),
      field("Password", { name: "password", type: "password", maxLength: 128, autocomplete: register ? "new-password" : "current-password", required: true }),
    ], register ? "Register" : "Log in", async ({ email, password }) => {
      if (register) await api("POST", "/api/users", { email, password });
      try {
        me = (await api("POST", "/api/auth/login", { email, password })).user;
      } catch (problem) {
        if (register) throw new Error(`Account created, but login failed: ${problem.message} Please log in separately.`);
        if (problem.status === 401) throw new Error("Incorrect email or password, or the account is unavailable.");
        throw problem;
      }
      isAdmin = false;
      drawNav();
      await checkAdmin();
      drawNav();
      toast("You are logged in.");
      location.hash = "#/";
    }),
    el("p", {}, el("a", register ? { href: "#/login", textContent: "Already registered? Log in" } : { href: "#/register", textContent: "Need an account? Register" })))];
}

function createPage() {
  if (!me) return [el("h1", { textContent: "Create auction" }), el("p", {}, el("a", { href: "#/login", textContent: "Log in" }), " to create an auction.")];
  const optionalNumber = (value) => value === "" ? null : Number(value);
  return [el("div", { className: "narrow" }, el("h1", { textContent: "Create auction" }), form([
    field("Auction name", { name: "name", maxLength: 200, required: true }),
    field("Starting price (kr)", { name: "startingPrice", type: "number", min: 1000, max: 9999999999, step: 1, required: true }),
    field("Buy now price (kr, optional)", { name: "buyNowPrice", type: "number", min: 0, max: 9999999999.99, step: "0.01" }),
    field("Start time (optional; local time)", { name: "startTime", type: "datetime-local" }),
    field("End time (local time)", { name: "endTime", type: "datetime-local", required: true }),
    field("Car model", { name: "carModel", maxLength: 200 }),
    field("Model year", { name: "modelYear", type: "number", min: 0, max: 65535, step: 1 }),
    field("Mileage (km)", { name: "mileageKm", type: "number", min: 0, max: 4294967295, step: 1 }),
    field("Transmission", { name: "transmission", maxLength: 50 }),
    field("Fuel type", { name: "fuelType", maxLength: 50 }),
    field("Color", { name: "color", maxLength: 50 }),
    el("label", {}, "Description", el("textarea", { name: "description", rows: 4 })),
  ], "Create auction", async (values) => {
    const created = await api("POST", "/api/auctions", {
      name: values.name,
      startingPrice: Number(values.startingPrice),
      buyNowPrice: optionalNumber(values.buyNowPrice),
      startTime: values.startTime ? new Date(values.startTime).toISOString() : null,
      endTime: new Date(values.endTime).toISOString(),
      carModel: values.carModel || null,
      modelYear: optionalNumber(values.modelYear),
      mileageKm: optionalNumber(values.mileageKm),
      transmission: values.transmission || null,
      fuelType: values.fuelType || null,
      color: values.color || null,
      description: values.description || null,
    });
    toast("Auction created. You can upload images on its detail page.");
    location.hash = `#/auction/${created.id}`;
  }))];
}

async function adminPage() {
  if (!me) return [el("h1", { textContent: "Administration" }), el("p", {}, el("a", { href: "#/login", textContent: "Log in" }), " to continue.")];
  if (!isAdmin) return [el("h1", { textContent: "Administration" }), el("p", { className: "error", textContent: "Administrator access is required." })];
  const users = await api("GET", "/api/admin/users");
  return [el("h1", { textContent: "User administration" }),
    ...users.map((user) => {
      const action = user.isAdmin ? null : user.isBlocked
        ? form([], "Unblock", async () => {
          await api("PATCH", `/api/admin/users/${user.id}/unblock`);
          toast("User unblocked.");
          await render();
        })
        : form([field("Blocking reason", { name: "reason", maxLength: 500, required: true })], "Block", async ({ reason }) => {
          await api("PATCH", `/api/admin/users/${user.id}/block`, { reason });
          toast("User blocked.");
          await render();
        });
      return el("section", { className: "user-panel" },
        el("h2", { textContent: user.email }),
        el("p", { textContent: user.isAdmin ? "Administrator" : user.isBlocked ? `Blocked: ${user.blockReason}` : "Active" }),
        action);
    })];
}

async function render() {
  const current = ++renderId;
  const route = location.hash.slice(1) || "/";
  const match = route.match(/^\/auction\/(\d+)$/);
  view.replaceChildren(el("div", { className: "wrap" }, el("p", { textContent: "Loading..." })));
  let content;
  try {
    content = match ? await detailPage(match[1])
      : route === "/" ? browsePage()
      : route === "/login" ? authPage(false)
      : route === "/register" ? authPage(true)
      : route === "/create" ? createPage()
      : route === "/mine" ? await myAuctionsPage(false)
      : route === "/bids" ? await myAuctionsPage(true)
      : route === "/admin" ? await adminPage()
      : [el("h1", { textContent: "Page not found" }), el("a", { href: "#/", textContent: "All auctions" })];
  } catch (problem) {
    const retry = el("button", { type: "button", textContent: "Try again" });
    retry.addEventListener("click", render);
    content = [el("h1", { textContent: "Could not load this page" }), el("p", { className: "error", textContent: problem.message }), retry];
  }
  if (current !== renderId) return;
  view.replaceChildren(el("div", { className: "wrap" }, ...content));
}

window.addEventListener("hashchange", () => {
  window.scrollTo(0, 0);
  render().then(() => view.focus());
});

(async () => {
  try {
    me = (await api("GET", "/api/auth/login")).user;
  } catch (problem) {
    if (problem.status !== 401) toast(`Session check failed: ${problem.message}`);
  }
  if (me) {
    try {
      await checkAdmin();
    } catch (problem) {
      if (problem.status === 401) me = null;
      else toast(`Administrator check failed: ${problem.message}`);
    }
  }
  drawNav();
  await render();
})();
