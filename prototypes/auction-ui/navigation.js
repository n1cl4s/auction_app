const frontendBase =
    location.pathname === "/app" ||
    location.pathname.startsWith("/app/")
        ? "/app"
        : "";

function frontendPath(path = "/") {
    return path === "/"
        ? frontendBase || "/"
        : frontendBase + path;
}

const navigation = document.querySelector(".navigation");

function createLink(label, href, className = "") {
    const link = document.createElement("a");
    link.textContent = label;
    link.href = frontendPath(href);
    link.className = className;
    return link;
}

function createButton(label, action) {
    const button = document.createElement("button");
    button.type = "button";
    button.textContent = label;
    button.className = "login-link";
    button.addEventListener("click", action);
    return button;
}

function showGuest() {
    navigation.replaceChildren(
        createLink("Explore", "/", location.pathname === frontendPath("/") ? "active" : ""),
        createLink("Log in", "/account", "login-link")
    );
}

async function logout(event) {
    const button = event.currentTarget;
    button.disabled = true;

    try {
        const csrf = await fetch("/api/auth/csrf", {
            credentials: "same-origin",
            cache: "no-store"
        });

        if (!csrf.ok) {
            throw new Error("CSRF request failed");
        }

        const { token } = await csrf.json();

        if (!token) {
            throw new Error("Missing CSRF token");
        }

        const response = await fetch("/api/auth/login", {
            method: "DELETE",
            credentials: "same-origin",
            headers: {
                "X-CSRF-TOKEN": token
            }
        });

        if (!response.ok) {
            throw new Error("Logout failed");
        }

        window.location.assign(frontendPath("/"));
    } catch {
        alert("Unable to log out. Please try again.");
    } finally {
        button.disabled = false;
    }
}

async function loadNavigation() {
    if (!navigation) return;

    try {
        const response = await fetch("/api/auth/login", {
            credentials: "same-origin",
            cache: "no-store"
        });

        if (response.status === 401) {
            showGuest();
            return;
        }

        if (!response.ok) {
            throw new Error("Session check failed");
        }

        const session = await response.json();

        if (!session.authenticated || !session.user) {
            showGuest();
            return;
        }

        navigation.replaceChildren(
            createLink("Explore", "/", location.pathname === frontendPath("/") ? "active" : "")
        );

        const account = document.createElement("span");
        account.textContent = session.user.email;
        account.className = "account-email";

        navigation.append(
            createLink(
                "My bids",
                "/my-bids",
                location.pathname === frontendPath("/my-bids") ? "active" : ""
            ),
            createLink(
                "My auctions",
                "/my-auctions",
                location.pathname === frontendPath("/my-auctions") ? "active" : ""
            ),
            createLink(
                "My profile",
                "/profile",
                window.location.pathname === frontendPath("/profile") ? "active" : ""
            ),
            account,
            createButton("Log out", logout)
        );

        const admin = await fetch("/api/auth/admin", {
            credentials: "same-origin",
            cache: "no-store"
        });

        if (admin.ok) {
            const adminLink = createLink(
                "Administration",
                "/admin",
                location.pathname === frontendPath("/admin") ? "active" : ""
            );

            navigation.insertBefore(adminLink, account);
        }
    } catch {
        navigation.replaceChildren(
            createLink("Explore", "/", location.pathname === frontendPath("/") ? "active" : "")
        );

        const status = document.createElement("span");
        status.textContent = "Account unavailable";
        navigation.append(status);
    }
}

function initializeMobileNavigation() {
    if (!navigation) return;

    navigation.id = "site-navigation";
    navigation.setAttribute("aria-label", "Main navigation");

    const toggle = document.createElement("button");

    toggle.type = "button";
    toggle.className = "mobile-menu-toggle";
    toggle.textContent = "☰";
    toggle.setAttribute("aria-label", "Open navigation");
    toggle.setAttribute("aria-controls", navigation.id);
    toggle.setAttribute("aria-expanded", "false");

    navigation.before(toggle);

    function setMenu(open) {
        navigation.classList.toggle("menu-open", open);

        toggle.setAttribute(
            "aria-expanded", String(open)
        );

        toggle.setAttribute(
            "aria-label",
            open ? "Close navigation" : "Open navigation"
        );

        toggle.textContent = open ? "×" : "☰";
    }

    toggle.addEventListener("click", () => {
        setMenu(!navigation.classList.contains("menu-open"));
    });

    navigation.addEventListener("click", event => {
        if (event.target.closest("a")) {
            setMenu(false);
        }
    });

    document.addEventListener("keydown", event => {
        if (event.key === "Escape" &&
            navigation.classList.contains("menu-open")) {
            setMenu(false);
            toggle.focus();
        }
    });

    const desktop = window.matchMedia("(min-width: 1001px)");

    desktop.addEventListener("change", () => {
        setMenu(false);
    });
}

initializeMobileNavigation();
loadNavigation();
