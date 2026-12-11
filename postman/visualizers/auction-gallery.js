const template = `

<style>
:root {
    --background: #F3EEE7;
    --surface: #FCFAF7;
    --border: #D8CFC3;
    --accent: #81705C;
    --text: #302820;
    --muted: #71695F;
}

* {
    box-sizing: border-box;
}

body {
    margin: 0;
    background: var(--background);
    color: var(--text);
    font-family: Arial, Helvetica, sans-serif;
    font-size: 14px;
}

header {
    display: flex;
    align-items: center;
    justify-content: space-between;
    padding: 18px 6%;
    background: var(--surface);
    border-bottom: 1px solid var(--border);
}

.logo {
    font-family: Georgia, serif;
    font-size: 36px;
    font-weight: normal;
    letter-spacing: -1.5px;
}

.navigation {
    display: flex;
    gap: 30px;
    align-items: center;
}

.navigation span {
    font-size: 14px;
    color: var(--muted);
}

.navigation .active {
    color: var(--text);
    border-bottom: 1px solid var(--accent);
    padding-bottom: 6px;
}

.hero {
    position: relative;
    overflow: hidden;
    min-height: 235px;
    padding: 45px 6% 60px;
    background: linear-gradient(
        105deg,
        #F3EEE7 0%,
        #E8DFD3 100%
    );
}

.hero h1 {
    font-family: Georgia, serif;
    font-size: clamp(32px, 5vw, 56px);
    font-weight: normal;
    letter-spacing: -1.5px;
    margin: 0 0 14px;
}

.hero p {
    font-family: Georgia, serif;
    font-size: 19px;
    line-height: 1.5;
    color: var(--muted);
    max-width: 550px;
}

.hero::after {
    content: "";
    display: block;
    width: 65px;
    height: 1px;
    background: var(--accent);
    margin-top: 25px;
}

main {
    max-width: 1600px;
    margin: auto;
    padding: 0 5% 40px;
}

.filters {
    position: relative;
    display: flex;
    flex-wrap: wrap;
    gap: 14px;
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: 9px;
    padding: 18px;
    margin: -25px 0 25px;
    box-shadow: 0 6px 20px rgba(48,40,32,.05);
}

input, select {
    background: #FFFFFF;
    color: var(--text);
    border: 1px solid var(--border);
    border-radius: 5px;
    padding: 13px 15px;
    font-family: inherit;
    font-size: 14px;
    outline-offset: 3px;
}

input {
    flex: 2;
    min-width: 200px;
}

select {
    flex: 1;
    min-width: 140px;
}

#count {
    color: var(--muted);
    font-size: 13px;
    margin: 0 0 20px;
}

.grid {
    display: grid;
    grid-template-columns: repeat(3, minmax(0, 1fr));
    gap: 24px;
}

.car-card {
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: 9px;
    overflow: hidden;
    box-shadow: 0 3px 12px rgba(48,40,32,.05);
    transition: box-shadow .25s, transform .25s;
}

.car-card:hover {
    transform: translateY(-3px);
    box-shadow: 0 10px 24px rgba(48,40,32,.10);
}

.image-wrap {
    position: relative;
    background: #E8E1D8;
    aspect-ratio: 16 / 10;
    overflow: hidden;
}

.image-wrap img {
    width: 100%;
    height: 100%;
    object-fit: cover;
    transition: transform .4s ease;
}

.car-card:hover .image-wrap img {
    transform: scale(1.025);
}

.status {
    position: absolute;
    top: 12px;
    left: 12px;
    padding: 7px 12px;
    background: #F3EEE7;
    color: #453A30;
    border-radius: 4px;
    font-size: 11px;
    font-weight: 500;
}

.status.closed {
    background: #E0DEDA;
    color: #4B4742;
}

.status.upcoming {
    background: #E9DBC4;
    color: #594526;
}

.status.unknown {
    background: #E0DEDA;
    color: #4B4742;
}

.content {
    padding: 18px;
}

h2 {
    font-family: Georgia, serif;
    font-size: 22px;
    line-height: 1.3;
    font-weight: normal;
    margin: 0 0 10px;
}

.specs {
    display: flex;
    flex-wrap: wrap;
    gap: 8px;
    color: var(--muted);
    font-size: 12px;
}

.specs span {
    padding-right: 8px;
    border-right: 1px solid var(--border);
}

.specs span:last-child {
    border: none;
}

.price {
    border-top: 1px solid var(--border);
    margin-top: 16px;
    padding-top: 14px;
}

.label {
    color: var(--muted);
    font-size: 12px;
}

.amount {
    font-family: Georgia, serif;
    font-weight: normal;
    font-size: 26px;
    margin: 5px 0 10px;
}

.countdown {
    color: #675441;
    font-size: 12px;
    margin: 15px 0;
}

details {
    margin-top: 15px;
}

summary {
    cursor: pointer;
    background: var(--accent);
    color: white;
    padding: 11px 16px;
    border-radius: 5px;
    text-align: center;
    font-size: 13px;
    list-style: none;
    transition: background .2s;
}

summary:hover {
    background: #665645;
}

summary::-webkit-details-marker {
    display: none;
}

.description {
    font-size: 13px;
    line-height: 1.7;
    color: var(--muted);
}

footer {
    background: #E9E1D7;
    border-top: 1px solid var(--border);
    color: var(--muted);
    text-align: center;
    padding: 28px;
}

@media (max-width: 950px) {
    .grid {
        grid-template-columns: repeat(2, minmax(0, 1fr));
    }
}

@media (max-width: 580px) {
    .grid {
        grid-template-columns: 1fr;
    }

    .navigation {
        gap: 12px;
    }

    .hero {
        padding: 30px 6% 50px;
    }

    input, select {
        width: 100%;
    }
}

@media (prefers-reduced-motion: reduce) {
    * {
        transition: none !important;
    }
}

input, select {
    box-sizing: border-box;
    height: 46px;
    min-height: 46px;
    line-height: normal;
    padding: 0 14px;
    font-size: 14px;
    vertical-align: middle;
}

select {
    padding-right: 28px;
}

.filters {
    align-items: center;
}


header {
    padding: 14px 6%;
}

.hero {
    min-height: 250px;
    padding: 38px 6% 52px;
    isolation: isolate;
}

.hero-image {
    position: absolute;
    top: 0;
    right: 0;
    width: 58%;
    height: 100%;
    object-fit: cover;
    object-position: center 55%;
    z-index: -2;
}

.hero::before {
    content: "";
    position: absolute;
    inset: 0;
    background: linear-gradient(
        90deg,
        #F3EEE7 0%,
        #F3EEE7 37%,
        rgba(243,238,231,.92) 44%,
        rgba(243,238,231,0) 78%
    );
    z-index: -1;
}

.filters {
    padding: 14px;
    gap: 12px;
}

@media (max-width: 700px) {
    .hero-image {
        opacity: .20;
        width: 100%;
    }
}


.login-link {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    padding: 10px 24px;
    background: #81705C;
    color: #FFFFFF;
    text-decoration: none;
    border-radius: 5px;
    font-size: 14px;
    transition: background .2s;
}

.login-link:hover {
    background: #665645;
}

.login-link:focus-visible {
    outline: 2px solid #675441;
    outline-offset: 3px;
}

</style>


<header>
    <div class="logo">auction.</div>
    <nav class="navigation">
        <span class="active">Explore</span>
        <a class="login-link" href="/account">Log in</a>
    </nav>
</header>

<section class="hero">
    {{#if heroImage}}
    <img class="hero-image" src="{{heroImage}}" alt="">
    {{/if}}
    <h1>Find your next car</h1>
    <p>Discover classic cars and exclusive vehicles.</p>
</section>

<main>
    <div class="filters">
        <input id="search" placeholder="Search for a car..."
               aria-label="Search cars">

        <select id="transmission" aria-label="Transmission">
            <option value="">All transmissions</option>
            <option value="manual">Manual</option>
            <option value="automatic">Automatic</option>
        </select>

        <select id="fuel" aria-label="Fuel">
            <option value="">All fuel types</option>
        </select>

        <select id="sort" aria-label="Sort auctions">
            <option value="">Sort by</option>
            <option value="priceAsc">Price: Low to high</option>
            <option value="priceDesc">Price: High to low</option>
            <option value="yearDesc">Newest model year</option>
            <option value="yearAsc">Oldest model year</option>
        </select>
    </div>

    <div id="count" aria-live="polite"></div>

    <div class="grid" id="gallery">
        {{#each cars}}
        <article class="car-card"
            data-name="{{name}} {{carModel}}"
            data-transmission="{{transmission}}"
            data-fuel="{{fuelType}}"
            data-price="{{sortPrice}}"
            data-year="{{modelYear}}">

            <div class="image-wrap">
                {{#if imageUrl}}
                <img src="{{imageUrl}}" alt="{{name}}"
                     loading="lazy"
                     onerror="this.style.display='none'">
                {{else}}
                <p>No image available</p>
                {{/if}}

                <span class="status {{statusClass}}">
                    {{status}}
                </span>
            </div>

            <div class="content">
                <h2>{{name}}</h2>

                <div class="specs">
                    <span>{{modelYear}}</span>
                    <span>{{mileage}}</span>
                    <span>{{transmission}}</span>
                    <span>{{fuelType}}</span>
                </div>

                <div class="price">
                    <div class="label">{{priceLabel}}</div>
                    <div class="amount">{{price}}</div>

                    <div class="label">
                        Buy now: {{buyNow}}
                    </div>
                </div>

                <div class="countdown"
                     data-status="{{statusClass}}"
                     data-end="{{endTime}}"
                     data-start="{{startTime}}">
                </div>

                <details>
                    <summary>View auction</summary>
                    <div class="description">
                        <p>{{description}}</p>
                        <p>Auction ID: {{id}}</p>
                        <p>Ends: {{formattedEnd}}</p>
                        <p>Number of bids: {{bidCount}}</p>
                        {{#if winnerId}}
                        <p>Winner ID: {{winnerId}}</p>
                        {{/if}}
                    </div>
                </details>
            </div>
        </article>
        {{/each}}
    </div>
</main>

<footer>
    Simple Car Auctions · UI/UX Prototype
</footer>

<script>
const cards = Array.from(
    document.querySelectorAll('.car-card')
);

const gallery = document.getElementById('gallery');

const fuelSelect = document.getElementById('fuel');

const fuels = [...new Set(
    cards.map(c => c.dataset.fuel).filter(Boolean)
)];

fuels.forEach(fuel => {
    const option = document.createElement('option');
    option.value = fuel;
    option.textContent = fuel;
    fuelSelect.appendChild(option);
});

function updateGallery() {
    const search = document.getElementById('search')
        .value.toLowerCase();

    const transmission =
        document.getElementById('transmission').value;

    const fuel = fuelSelect.value;

    const sort =
        document.getElementById('sort').value;

    const sorted = cards.slice();

    sorted.sort((a, b) => {
        if (sort === 'priceAsc')
            return +a.dataset.price - +b.dataset.price;

        if (sort === 'priceDesc')
            return +b.dataset.price - +a.dataset.price;

        if (sort === 'yearAsc')
            return +a.dataset.year - +b.dataset.year;

        if (sort === 'yearDesc')
            return +b.dataset.year - +a.dataset.year;

        return 0;
    });

    let visible = 0;

    sorted.forEach(card => {
        const match =
            card.dataset.name.toLowerCase().includes(search)
            && (!transmission ||
                card.dataset.transmission === transmission)
            && (!fuel || card.dataset.fuel === fuel);

        card.style.display = match ? '' : 'none';

        if (match) visible++;

        gallery.appendChild(card);
    });

    document.getElementById('count').textContent =
        visible + ' of ' + cards.length + ' auctions';
}

function updateCountdowns() {
    document.querySelectorAll('.countdown')
        .forEach(element => {
            if (element.dataset.status === 'closed') {
                element.textContent = 'Auction ended';
                return;
            }

            const upcoming =
                element.dataset.status === 'upcoming'
                && Date.parse(element.dataset.start) > Date.now();

            const target = upcoming
                ? element.dataset.start
                : element.dataset.end;

            const remaining =
                Date.parse(target) - Date.now();

            if (!Number.isFinite(remaining)) {
                element.textContent = 'Time unavailable';
                return;
            }

            if (remaining <= 0) {
                element.textContent = 'Auction ended';
                return;
            }

            const days =
                Math.floor(remaining / 86400000);

            const hours =
                Math.floor(remaining / 3600000) % 24;

            const minutes =
                Math.floor(remaining / 60000) % 60;

            const seconds =
                Math.floor(remaining / 1000) % 60;

            element.textContent =
                (upcoming ? 'Starts in: ' : 'Time left: ')
                + days + 'd '
                + hours + 'h '
                + minutes + 'm '
                + seconds + 's';
        });
}

document.querySelectorAll('input, select')
    .forEach(element => {
        element.addEventListener('input', updateGallery);
    });

updateGallery();
updateCountdowns();
setInterval(updateCountdowns, 1000);
</script>
`;

const baseUrl = pm.variables
    .replaceIn("{{baseUrl}}")
    .replace(/\/+$/, "");

const auctions = pm.response.json();

const money = value => value == null
    ? "Not available"
    : Number(value).toLocaleString("sv-SE") + " kr";

async function getJson(url) {
    return new Promise(resolve => {
        pm.sendRequest(url, (error, response) => {
            if (error || response.code !== 200) {
                resolve(null);
                return;
            }

            try {
                resolve(response.json());
            } catch {
                resolve(null);
            }
        });
    });
}

async function render() {
    const cars = [];

    for (const auction of auctions) {
        const detail = await getJson(
            baseUrl + "/api/auctions/" + auction.id
        );

        const images = await getJson(
            baseUrl + "/api/auctions/"
            + auction.id + "/images"
        );

        const data = {
            ...auction,
            ...(detail || {})
        };

        const image = Array.isArray(images)
            ? images.slice().sort(
                (a,b) => a.displayOrder - b.displayOrder
              )[0]
            : null;

        const ended = data.ended === true
            || Date.parse(data.endTime) <= Date.now();

        const upcoming = !ended
            && Date.parse(data.startTime) > Date.now();

        cars.push({
            ...data,

            imageUrl: image
                ? baseUrl + image.url
                : "",

            status: ended
                ? "Closed"
                : upcoming
                    ? "Upcoming"
                    : detail
                        ? "Active auction"
                        : "Status unverified",

            statusClass: ended
                ? "closed"
                : upcoming
                    ? "upcoming"
                    : detail
                        ? "active"
                        : "unknown",

            mileage: data.mileageKm == null
                ? "Unknown mileage"
                : Number(data.mileageKm)
                    .toLocaleString("sv-SE") + " km",

            priceLabel: data.currentPrice != null
                ? "Current bid"
                : "Starting price",

            price: money(
                data.currentPrice ?? data.startingPrice
            ),

            sortPrice:
                data.currentPrice ?? data.startingPrice ?? 0,

            buyNow: money(data.buyNowPrice),

            formattedEnd:
                new Date(data.endTime)
                    .toLocaleString("sv-SE"),

            bidCount: Array.isArray(data.bids)
                ? data.bids.length
                : "Unknown"
        });
    }

    pm.visualizer.set(template, { cars, heroImage: cars[0]?.imageUrl });
}

pm.test("Auction catalogue loaded", function () {
    pm.response.to.have.status(200);
    pm.expect(auctions).to.be.an("array");
});

if (pm.response.code === 200 && Array.isArray(auctions)) {
    render().catch(error => {
        console.error("Gallery error:", error);
    });
}
