import html
import json
import os
import re
import urllib.request

from auth_proxy import proxy_auth

from datetime import datetime, timezone
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import urlsplit, parse_qsl, urlencode

API = os.environ.get("AUCTION_API_URL", "http://localhost:5000")
ROOT = Path(__file__).resolve().parents[2]

SOURCE = ROOT / "postman/visualizers/auction-gallery.js"


def get_json(path):
    with urllib.request.urlopen(API + path, timeout=15) as response:
        return json.load(response)


def money(value):
    if value is None:
        return "Not available"

    return f"{value:,.0f}".replace(",", " ") + " kr"


def timestamp(value):
    return datetime.fromisoformat(value.replace("Z", "+00:00"))


def load_cars(query="", auctions=None):
    cars = []
    now = datetime.now(timezone.utc)

    if auctions is None:
        auctions = get_json(
            "/api/auctions" + ("?" + query if query else "")
        )

    for auction in auctions:
        auction_id = auction["id"]

        detail = get_json(f"/api/auctions/{auction_id}")
        images = get_json(f"/api/auctions/{auction_id}/images")

        data = {**auction, **detail}

        images.sort(key=lambda image: image["displayOrder"])

        image_url = images[0]["url"] if images else ""

        ended = data.get("ended", False) or (
            timestamp(data["endTime"]) <= now
        )

        upcoming = not ended and (
            timestamp(data["startTime"]) > now
        )

        if ended:
            status = "Closed"
            status_class = "closed"
        elif upcoming:
            status = "Upcoming"
            status_class = "upcoming"
        else:
            status = "Active auction"
            status_class = "active"

        current_price = data.get("currentPrice")
        starting_price = data.get("startingPrice")

        price = (
            current_price
            if current_price is not None
            else starting_price
        )

        mileage = data.get("mileageKm")

        cars.append({
            **data,
            "imageUrl": image_url,
            "status": status,
            "statusClass": status_class,
            "mileage": (
                f"{mileage:,} km".replace(",", " ")
                if mileage is not None
                else "Unknown mileage"
            ),
            "priceLabel": (
                ("Highest bid" if ended else "Current bid")
                if current_price is not None
                else "Starting price"
            ),
            "price": money(price),
            "sortPrice": price or 0,
            "buyNow": money(data.get("buyNowPrice")),
            "formattedEnd": timestamp(
                data["endTime"]
            ).astimezone().strftime("%Y-%m-%d %H:%M"),
            "bidCount": len(data.get("bids") or [])
        })

    return cars


def render_card(template, car):
    def conditional(match):
        key, content = match.groups()
        parts = content.split("{{else}}", 1)

        if car.get(key):
            return parts[0]

        return parts[1] if len(parts) > 1 else ""

    template = re.sub(
        r"{{#if (\w+)}}(.*?){{/if}}",
        conditional,
        template,
        flags=re.S
    )

    def replace_value(match):
        value = car.get(match.group(1))

        return html.escape(
            "" if value is None else str(value),
            quote=True
        )

    return re.sub(
        r"{{(\w+)}}",
        replace_value,
        template
    )


def render_page(query=""):
    source = SOURCE.read_text(encoding="utf-8")

    template = source.split(
        "const template = `", 1
    )[1].split("`;", 1)[0]

    allowed = {
        "search", "transmission", "fuelType",
        "maxPrice", "status", "sort", "order"
    }

    query = urlencode([
        (key, value)
        for key, value in parse_qsl(query)
        if key in allowed and value.strip()
    ])

    all_auctions = get_json("/api/auctions")

    cars = load_cars(
        query,
        auctions=None if query else all_auctions
    )

    hero_car = next(
        (
            car for car in cars
            if "mercedes" in car.get("name", "").lower()
        ),
        cars[0] if cars else {}
    )

    template = render_card(
        template.split("{{#each cars}}", 1)[0],
        {"heroImage": "/app/mercedes-benz-w128.png"}
    ) + "{{#each cars}}" + template.split(
        "{{#each cars}}", 1
    )[1]


    template = re.sub(
        r"{{#each cars}}(.*?){{/each}}",
        lambda match: "\n".join(
            render_card(match.group(1), car)
            for car in cars
        ),
        template,
        flags=re.S
    )

    template = re.sub(
        r"<details>.*?<summary>View auction</summary>.*?Auction ID: ([0-9]+).*?</details>",
        lambda match: (
            '<a class="auction-link" href="/auction/'
            + match.group(1)
            + '">View auction</a>'
        ),
        template,
        flags=re.S
    )

    template += """
    <style>
    .auction-link {
        display: block;
        margin-top: 16px;
        padding: 12px 16px;
        background: #81705C;
        color: white;
        text-align: center;
        text-decoration: none;
        border-radius: 5px;
        font-size: 13px;
    }

    .auction-link:hover {
        background: #665645;
    }
    </style>
    """

    template += (
        '<link rel="stylesheet" href="/navigation.css">'
        '<script src="/navigation.js"></script>'
    )

    def options(field):
        values = sorted({
            str(auction[field])
            for auction in all_auctions
            if auction.get(field)
        }, key=str.casefold)

        return "".join(
            '<option value="' + html.escape(value, quote=True)
            + '">' + html.escape(
                "LPG" if value.lower() == "lpg"
                else value[:1].upper() + value[1:]
            ) + '</option>'
            for value in values
        )

    filters = Path(__file__).with_name(
        "gallery-filters.html"
    ).read_text(encoding="utf-8")

    filters = filters.replace(
        "{{transmissionOptions}}",
        options("transmission")
    ).replace(
        "{{fuelOptions}}",
        options("fuelType")
    )

    template, count = re.subn(
        r'<div class="filters">.*?</div>',
        lambda _: filters,
        template,
        count=1,
        flags=re.S
    )
    assert count == 1

    template, count = re.subn(
        r"const cards = Array.from\(.*?(?=function updateCountdowns\(\))",
        "",
        template,
        count=1,
        flags=re.S
    )
    assert count == 1

    template, count = re.subn(
        r"document.querySelectorAll\('input, select'\).*?updateGallery\(\);",
        "",
        template,
        count=1,
        flags=re.S
    )
    assert count == 1

    result_count = (
        str(len(cars)) + " of "
        + str(len(all_auctions)) + " auctions"
    )

    template = template.replace(
        '<div id="count" aria-live="polite"></div>',
        '<div id="count" aria-live="polite">'
        + result_count + '</div>',
        1
    )

    if not cars:
        template = template.replace(
            '<div class="grid" id="gallery">',
            '<div class="grid" id="gallery">'
            '<p>No auctions match your filters.</p>',
            1
        )

    return (
        '<!DOCTYPE html>'
        '<html lang="en">'
        '<head>'
        '<meta charset="utf-8">'
        '<meta name="viewport" '
        'content="width=device-width, initial-scale=1">'
        '<title>auction. | Car Auctions</title>'
        '</head>'
        '<body>' + template + '</body></html>'
    )


class Handler(BaseHTTPRequestHandler):
    def do_POST(self):
        path = urlsplit(self.path).path

        if not proxy_auth(self, path):
            self.send_error(404)

    def do_PATCH(self):
        path = urlsplit(self.path).path

        if not proxy_auth(self, path):
            self.send_error(404)

    def do_DELETE(self):
        path = urlsplit(self.path).path

        if not proxy_auth(self, path):
            self.send_error(404)

    def do_GET(self):
        path = urlsplit(self.path).path

        if proxy_auth(self, path):
            return

        try:
            if path in (
                "/app/images/no-image-available.png",
                "/images/no-image-available.png",
            ):
                data = (
                    Path(__file__).parent
                    / "images/no-image-available.png"
                ).read_bytes()
                self.send_response(200)
                self.send_header("Content-Type", "image/png")
                self.send_header("Content-Length", str(len(data)))
                self.end_headers()
                self.wfile.write(data)
                return

            if path == "/app/mercedes-benz-w128.png":
                data = (ROOT / "Database/sample-images/mercedes-benz-w128.png").read_bytes()
                self.send_response(200)
                self.send_header("Content-Type", "image/png")
                self.send_header("Content-Length", str(len(data)))
                self.end_headers()
                self.wfile.write(data)
                return

            if path in ("/navigation.js", "/navigation.css"):
                content = Path(__file__).with_name(
                    path[1:]
                ).read_bytes()

                content_type = (
                    "application/javascript"
                    if path.endswith(".js")
                    else "text/css"
                )

                self.send_response(200)
                self.send_header(
                    "Content-Type", content_type
                )
                self.send_header("Cache-Control", "no-store")
                self.end_headers()
                self.wfile.write(content)

            elif path == "/admin":
                content = Path(__file__).with_name(
                    "admin.html"
                ).read_bytes()

                self.send_response(200)
                self.send_header(
                    "Content-Type",
                    "text/html; charset=utf-8"
                )
                self.send_header("Cache-Control", "no-store")
                self.end_headers()
                self.wfile.write(content)

            elif path == "/create-auction":
                content = Path(__file__).with_name(
                    "create-auction.html"
                ).read_bytes()

                self.send_response(200)
                self.send_header(
                    "Content-Type",
                    "text/html; charset=utf-8"
                )
                self.send_header("Cache-Control", "no-store")
                self.end_headers()
                self.wfile.write(content)

            elif re.fullmatch(r"/auction/[0-9]+", path):
                content = Path(__file__).with_name(
                    "auction.html"
                ).read_bytes()

                self.send_response(200)
                self.send_header(
                    "Content-Type",
                    "text/html; charset=utf-8"
                )
                self.send_header("Cache-Control", "no-store")
                self.end_headers()
                self.wfile.write(content)

            elif path in ("/my-bids", "/my-auctions"):
                content = Path(__file__).with_name(
                    "my-auctions.html"
                ).read_bytes()

                self.send_response(200)
                self.send_header(
                    "Content-Type",
                    "text/html; charset=utf-8"
                )
                self.send_header("Cache-Control", "no-store")
                self.end_headers()
                self.wfile.write(content)

            elif path in ("/account", "/profile"):
                filename = (
                    "profile.html"
                    if path == "/profile"
                    else "auth.html"
                )

                content = Path(__file__).with_name(
                    filename
                ).read_bytes()

                self.send_response(200)
                self.send_header(
                    "Content-Type",
                    "text/html; charset=utf-8"
                )
                self.send_header("Cache-Control", "no-store")
                self.end_headers()
                self.wfile.write(content)

            elif path == "/":
                content = render_page(
                    urlsplit(self.path).query
                ).encode("utf-8")

                self.send_response(200)
                self.send_header(
                    "Content-Type",
                    "text/html; charset=utf-8"
                )
                self.end_headers()
                self.wfile.write(content)

            elif re.fullmatch(
                r"/api/auctions/\d+/images/\d+",
                path
            ):
                with urllib.request.urlopen(
                    API + path, timeout=15
                ) as response:
                    content = response.read()
                    content_type = response.headers.get(
                        "Content-Type", ""
                    ).split(";")[0].strip().lower()

                    if content_type not in (
                        "image/jpeg", "image/png"
                    ):
                        self.send_error(415)
                        return

                    self.send_response(200)
                    self.send_header(
                        "Content-Type", content_type
                    )
                    self.send_header(
                        "Content-Length", str(len(content))
                    )
                    self.end_headers()
                    self.wfile.write(content)

            else:
                self.send_error(404)

        except Exception as error:
            print("Preview error:", error)
            self.send_error(
                502,
                "Check that the Auction API is running."
            )


if __name__ == "__main__":
    port = int(os.environ.get("AUCTION_UI_PORT", "8080"))
    server = ThreadingHTTPServer(("127.0.0.1", port), Handler)
    print("Auction UI/UX preview")
    print(f"http://127.0.0.1:{server.server_port}")
    print("Press Ctrl+C to stop.", flush=True)
    server.serve_forever()
