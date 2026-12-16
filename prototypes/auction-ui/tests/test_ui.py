import json
import os
import re
import subprocess
import sys
import unittest
import urllib.request
import urllib.error
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
BASE = os.environ.get("AUCTION_UI_URL", "http://localhost:8080")


def request(path, method="GET", body=None, headers=None):
    req = urllib.request.Request(
        BASE + path,
        data=body,
        headers=headers or {},
        method=method
    )

    try:
        response = urllib.request.urlopen(req, timeout=30)
    except urllib.error.HTTPError as error:
        response = error

    with response:
        return response.status, response.read()


class StructureTests(unittest.TestCase):

    def test_html_structure(self):
        for path in sorted(ROOT.glob("*.html")):
            with self.subTest(file=path.name):
                text = path.read_text(
                    encoding="utf-8"
                ).lower()

                expected = (
                    0 if path.name == "gallery-filters.html"
                    else 1
                )

                for tag in (
                    "<!doctype html>",
                    "</html>",
                    "</body>"
                ):
                    self.assertEqual(
                        text.count(tag), expected
                    )

    def test_javascript_syntax(self):
        for path in sorted(ROOT.glob("*.html")):
            scripts = re.findall(
                r"<script>(.*?)</script>",
                path.read_text(encoding="utf-8"),
                re.S
            )

            for index, script in enumerate(scripts):
                with self.subTest(
                    file=path.name, script=index
                ):
                    subprocess.run(
                        ["node", "--check"],
                        input=script,
                        text=True,
                        encoding="utf-8",
                        check=True
                    )

        subprocess.run(
            ["node", "--check", str(ROOT / "navigation.js")],
            check=True
        )

    def test_python_syntax(self):
        for path in ROOT.glob("*.py"):
            with self.subTest(file=path.name):
                compile(
                    path.read_text(encoding="utf-8"),
                    str(path),
                    "exec"
                )


class PageTests(unittest.TestCase):

    def test_pages_available(self):
        routes = [
            "/",
            "/account",
            "/profile",
            "/my-bids",
            "/my-auctions",
            "/create-auction",
            "/admin",
            "/auction/1",
            "/navigation.js",
            "/navigation.css"
        ]

        for route in routes:
            with self.subTest(route=route):
                status, _ = request(route)
                self.assertEqual(status, 200)


class GalleryTests(unittest.TestCase):

    def test_backend_filtering_and_sorting(self):
        queries = [
            "",
            "?search=Mercedes",
            "?search=nonexistentvehicle12345",
            "?transmission=manual",
            "?fuelType=petrol",
            "?maxPrice=500000",
            "?status=active",
            "?status=upcoming",
            "?status=closed",
            "?sort=price&order=asc",
            "?sort=price&order=desc",
            "?sort=year&order=asc",
            "?sort=mileage&order=desc",
            "?sort=name&order=asc",
            "?sort=endtime&order=asc",
            "?transmission=manual&maxPrice=500000"
            "&sort=price&order=asc"
        ]

        for query in queries:
            with self.subTest(query=query):
                status, content = request(
                    "/api/auctions" + query
                )

                self.assertEqual(status, 200)

                expected = [
                    str(car["id"])
                    for car in json.loads(content)
                ]

                status, page = request("/" + query)

                self.assertEqual(status, 200)

                actual = re.findall(
                    r'href="/auction/([0-9]+)"',
                    page.decode("utf-8")
                )

                self.assertEqual(actual, expected)

    def test_empty_search_result(self):
        status, content = request(
            "/?search=nonexistentvehicle12345"
        )

        self.assertEqual(status, 200)
        self.assertIn(
            b"No auctions match your filters.",
            content
        )


class SecurityTests(unittest.TestCase):

    def test_anonymous_access_denied(self):
        routes = [
            "/api/auth/login",
            "/api/auth/admin",
            "/api/admin/users",
            "/api/users/1",
            "/api/auctions/mine",
            "/api/auctions/bidded"
        ]

        for route in routes:
            with self.subTest(route=route):
                status, _ = request(route)
                self.assertEqual(status, 401)

    def test_csrf_required(self):
        routes = [
            ("POST", "/api/auctions", b"{}"),
            ("POST", "/api/auctions/1/bids", b"{}"),
            ("POST", "/api/auctions/1/buy-now", b"{}"),
            (
                "PATCH",
                "/api/admin/users/1/block",
                b'{"reason":"Security test"}'
            ),
            (
                "PATCH",
                "/api/admin/users/1/unblock",
                None
            )
        ]

        for method, route, body in routes:
            with self.subTest(method=method, route=route):
                status, _ = request(
                    route,
                    method=method,
                    body=body,
                    headers={
                        "Origin": BASE,
                        "Content-Type": "application/json"
                    }
                )

                self.assertEqual(status, 400)

    def test_cross_origin_request_denied(self):
        status, _ = request(
            "/api/auctions",
            method="POST",
            body=b"{}",
            headers={
                "Origin": "https://example.invalid",
                "Content-Type": "application/json"
            }
        )

        self.assertEqual(status, 403)

    def test_untrusted_host_denied(self):
        status, _ = request(
            "/api/auctions",
            headers={"Host": "example.invalid:8080"}
        )
        self.assertEqual(status, 403)

    def test_unknown_api_route_denied(self):
        status, _ = request("/api/unknown-route")
        self.assertEqual(status, 404)




class ProxyConfigurationTests(unittest.TestCase):

    def test_frontend_proxies_use_configured_backend(self):
        for configured in (None, "http://127.0.0.1:12345"):
            with self.subTest(configured=configured):
                env = os.environ.copy()
                env.pop("AUCTION_API_URL", None)
                if configured is not None:
                    env["AUCTION_API_URL"] = configured
                result = subprocess.run(
                    [sys.executable, "-c",
                     "import server, auth_proxy; "
                     "print(server.API); print(auth_proxy.API)"],
                    cwd=ROOT, env=env, capture_output=True,
                    text=True, check=True
                )
                expected = configured or "http://localhost:5000"
                self.assertEqual(result.stdout.splitlines(), [expected, expected])

class MyBidsPathTests(unittest.TestCase):

    def test_my_bids_path_supports_app_prefix(self):
        page = (ROOT / "my-auctions.html").read_text(
            encoding="utf-8"
        )

        match = re.search(
            r"const isBids[ ]*=[ ]*(.*?);",
            page,
            re.S
        )

        self.assertIsNotNone(
            match,
            "My Bids path detection was not found."
        )

        expression = match.group(1)

        script = f"""
const paths = [
    "/my-bids",
    "/app/my-bids",
    "/my-auctions",
    "/app/my-auctions"
];

const results = paths.map(pathname => {{
    const location = {{ pathname }};
    return Boolean({expression});
}});

process.stdout.write(JSON.stringify(results));
"""

        result = subprocess.run(
            ["node", "-e", script],
            capture_output=True,
            text=True,
            check=True
        )

        self.assertEqual(
            json.loads(result.stdout),
            [True, True, False, False]
        )



class MyBidsSummaryTests(unittest.TestCase):

    def test_own_bid_summary_returns_latest_and_highest(self):
        page = (ROOT / "my-auctions.html").read_text(
            encoding="utf-8"
        )

        match = re.search(
            r"(function getOwnBidSummary\(.*?\n\})"
            r"(?=\s*async function createCard)",
            page,
            re.S
        )

        self.assertIsNotNone(
            match,
            "My Bids summary function was not found."
        )

        script = match.group(1) + """
const summary = getOwnBidSummary([
    { id: 1, amount: 5000, buyerId: 7, time: "2026-12-13T12:00:00Z" },
    { id: 2, amount: 9000, buyerId: 8, time: "2026-12-13T12:03:00Z" },
    { id: 3, amount: 7000, buyerId: 7, time: "2026-12-13T12:01:00Z" },
    { id: 4, amount: 6500, buyerId: 7, time: "2026-12-13T12:02:00Z" }
], 7);

process.stdout.write(JSON.stringify(summary));
"""

        result = subprocess.run(
            ["node", "-e", script],
            capture_output=True,
            text=True,
            check=True
        )

        self.assertEqual(
            json.loads(result.stdout),
            {"latestBid": 6500, "highestBid": 7000}
        )



class BuyNowDisplayTests(unittest.TestCase):

    def test_buy_now_price_visibility_only_depends_on_price(self):
        page = (ROOT / "auction.html").read_text(
            encoding="utf-8"
        )

        match = re.search(
            r"function shouldShowBuyNowPrice\(car\)\s*"
            r"\{\s*return car\.buyNowPrice != null;\s*\}",
            page
        )

        self.assertIsNotNone(
            match,
            "Buy Now price visibility function was not found."
        )

        script = match.group(0) + """
process.stdout.write(JSON.stringify([
    shouldShowBuyNowPrice({ buyNowPrice: 65000 }),
    shouldShowBuyNowPrice({ buyNowPrice: null }),
    shouldShowBuyNowPrice({ buyNowPrice: 0 })
]));
"""

        result = subprocess.run(
            ["node", "-e", script],
            capture_output=True,
            text=True,
            check=True
        )

        self.assertEqual(
            json.loads(result.stdout),
            [True, False, True]
        )



class VehicleDropdownTests(unittest.TestCase):

    def test_create_auction_uses_fixed_vehicle_dropdowns(self):
        page = (ROOT / "create-auction.html").read_text(
            encoding="utf-8"
        )

        expected = {
            "transmission": ["", "manual", "automatic"],
            "fuelType": [
                "", "petrol", "diesel", "electric",
                "hybrid", "lpg", "other"
            ]
        }

        for field, values in expected.items():
            with self.subTest(field=field):
                match = re.search(
                    r'<select\s+id="' + re.escape(field) +
                    r'"[^>]*>(.*?)</select>',
                    page,
                    re.S
                )

                self.assertIsNotNone(
                    match,
                    f"{field} must be a dropdown."
                )

                actual = re.findall(
                    r'<option\b[^>]*\bvalue="([^"]*)"',
                    match.group(1)
                )

                self.assertEqual(actual, values)

if __name__ == "__main__":
    unittest.main(verbosity=2)
