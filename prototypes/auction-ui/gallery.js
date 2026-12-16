(() => {
    "use strict";

    const gallery = document.getElementById("gallery");
    const count = document.getElementById("count");

    const allowedFilters = [
        "search",
        "transmission",
        "fuelType",
        "maxPrice",
        "status",
        "sort",
        "order"
    ];

    const money = value => value == null
        ? "Not available"
        : Number(value).toLocaleString("sv-SE") + " kr";

    async function getJson(path) {
        const response = await fetch(path, {
            credentials: "same-origin",
            cache: "no-store"
        });

        if (!response.ok) {
            throw new Error("Request failed: " + response.status);
        }

        return response.json();
    }

    function element(tag, className, value) {
        const node = document.createElement(tag);

        if (className) {
            node.className = className;
        }

        if (value != null) {
            node.textContent = String(value);
        }

        return node;
    }

    function getImageUrl(images, id) {
        if (!Array.isArray(images)) {
            return "";
        }

        const image = images.slice().sort(
            (a, b) => a.displayOrder - b.displayOrder
        )[0];

        const url = image?.url ?? "";

        const pattern = new RegExp(
            "^/api/auctions/" + id + "/images/[0-9]+$"
        );

        return pattern.test(url) ? url : "";
    }

    async function loadCar(auction) {
        const id = Number(auction.id);

        if (!Number.isSafeInteger(id) || id <= 0) {
            throw new Error("Invalid auction ID");
        }

        const [detail, images] = await Promise.all([
            getJson("/api/auctions/" + id),
            getJson("/api/auctions/" + id + "/images")
        ]);

        return {
            ...auction,
            ...detail,
            id,
            imageUrl: getImageUrl(images, id)
        };
    }

    function getStatus(car) {
        const end = Date.parse(car.endTime);
        const start = Date.parse(car.startTime);
        const now = Date.now();

        if (car.ended === true || end <= now) {
            return ["closed", "Closed"];
        }

        if (!Number.isFinite(start) || !Number.isFinite(end)) {
            return ["unknown", "Status unverified"];
        }

        if (start > now) {
            return ["upcoming", "Upcoming"];
        }

        return ["active", "Active auction"];
    }


function formatCarValue(value) {
    if (value == null || value === "") {
        return value;
    }

    const text = String(value);
    return text.toUpperCase() === "LPG"
        ? "LPG"
        : text.charAt(0).toUpperCase() + text.slice(1);
}

    function renderCar(car) {
        const card = element("article", "car-card");
        const imageWrap = element("div", "image-wrap");

        const image = element("img");
        const fallback = "/app/images/no-image-available.png";

        image.src = car.imageUrl || fallback;
        image.alt = car.imageUrl ? (car.name ?? "Auction car") : "No image available";
        image.loading = "lazy";
        if (image.src.endsWith("/no-image-available.png")) {
            image.classList.add("placeholder-image");
        }

        image.addEventListener("error", () => {
            if (image.getAttribute("src") !== fallback) {
                image.src = fallback;
            image.classList.add("placeholder-image");
                image.alt = "No image available";
            }
        });

        imageWrap.append(image);

        const [statusClass, status] = getStatus(car);

        imageWrap.append(
            element("span", "status " + statusClass, status)
        );

        const content = element("div", "content");

        content.append(
            element("h2", "", car.name)
        );

        const specs = element("div", "specs");

        const mileage = car.mileageKm == null
            ? "Unknown mileage"
            : Number(car.mileageKm)
                .toLocaleString("sv-SE") + " km";

        for (const value of [
            car.modelYear,
            mileage,
            formatCarValue(car.transmission),
            formatCarValue(car.fuelType)
        ]) {
            specs.append(element("span", "", value));
        }

        content.append(specs);

        const price = element("div", "price");

        const priceLabel = car.currentPrice == null
            ? "Starting price"
            : statusClass === "closed"
                ? "Highest bid"
                : "Current bid";

        price.append(
            element("div", "label", priceLabel),
            element(
                "div",
                "amount",
                money(car.currentPrice ?? car.startingPrice)
            )
        );

        if (car.buyNowPrice != null) {
            price.append(
                element("div", "label", "Buy now price"),
                element("div", "amount", money(car.buyNowPrice))
            );
        }

        content.append(price);

        const countdown = element("div", "countdown");
        countdown.dataset.start = car.startTime ?? "";
        countdown.dataset.end = car.endTime ?? "";
        countdown.dataset.closed = String(car.ended === true);

        content.append(countdown);

        const link = element(
            "a", "auction-link", "View auction"
        );

        link.href = "/app/auction/" + car.id;

        content.append(link);
        card.append(imageWrap, content);

        return card;
    }

    function updateCountdowns() {
        document.querySelectorAll(".countdown")
            .forEach(node => {
                const now = Date.now();
                const start = Date.parse(node.dataset.start);
                const end = Date.parse(node.dataset.end);

                if (node.dataset.closed === "true" || end <= now) {
                    node.textContent = "Auction ended";
                    return;
                }

                const upcoming = start > now;
                const remaining = (upcoming ? start : end) - now;

                if (!Number.isFinite(remaining)) {
                    node.textContent = "Time unavailable";
                    return;
                }

                const days = Math.floor(remaining / 86400000);
                const hours = Math.floor(remaining / 3600000) % 24;
                const minutes = Math.floor(remaining / 60000) % 60;
                const seconds = Math.floor(remaining / 1000) % 60;

                node.textContent =
                    (upcoming ? "Starts in: " : "Time left: ")
                    + days + "d "
                    + hours + "h "
                    + minutes + "m "
                    + seconds + "s";
            });
    }

    function populateOptions(auctions, field, selector) {
        const select = document.querySelector(selector);

        if (!select) {
            return;
        }

        const values = [...new Set(
            auctions.map(car => car[field]).filter(Boolean)
        )].sort((a, b) => a.localeCompare(b));

        for (const value of values) {
            if (![...select.options].some(o => o.value === value)) {
                const option = element("option", "", formatCarValue(value));
                option.value = value;
                select.append(option);
            }
        }

        select.value =
            new URLSearchParams(location.search).get(field) ?? "";
    }

    async function loadGallery() {
        const query = new URLSearchParams();

        for (const [key, value] of new URLSearchParams(location.search)) {
            if (allowedFilters.includes(key) && value.trim()) {
                query.append(key, value);
            }
        }

        const allAuctions = await getJson("/api/auctions");

        const auctions = query.size
            ? await getJson("/api/auctions?" + query.toString())
            : allAuctions;

        if (!Array.isArray(auctions) || !Array.isArray(allAuctions)) {
            throw new Error("Invalid auction response");
        }

        populateOptions(
            allAuctions,
            "transmission",
            '#transmission, select[name="transmission"]'
        );

        populateOptions(
            allAuctions,
            "fuelType",
            '#fuel, #fuelType, select[name="fuelType"]'
        );

        const cars = [];

        for (let i = 0; i < auctions.length; i += 4) {
            const batch = await Promise.all(
                auctions.slice(i, i + 4).map(loadCar)
            );

            cars.push(...batch);
        }

        gallery.replaceChildren();

        for (const car of cars) {
            gallery.append(renderCar(car));
        }

        count.textContent =
            cars.length + " of "
            + allAuctions.length + " auctions";

        if (!cars.length) {
            gallery.append(
                element("p", "", "No auctions match your filters.")
            );
        }


        updateCountdowns();
    }

    loadGallery().catch(error => {
        console.error("Gallery error:", error);

        gallery.replaceChildren();

        count.textContent =
            "Unable to load auctions. Please try again.";
    });

    setInterval(updateCountdowns, 1000);
})();
