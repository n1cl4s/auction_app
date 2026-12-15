import os
import re
import urllib.error
import urllib.request
from urllib.parse import urlsplit

API = os.environ.get("AUCTION_API_URL", "http://localhost:5000")

ALLOWED_ROUTES = {
    ("GET", "/api/admin/users"),
    ("POST", "/api/auctions"),
    ("GET", "/api/auctions"),

    ("GET", "/api/auctions/bidded"),
    ("GET", "/api/auctions/mine"),

    ("GET", "/api/auth/csrf"),
    ("GET", "/api/auth/login"),
    ("POST", "/api/auth/login"),
    ("DELETE", "/api/auth/login"),
    ("GET", "/api/auth/admin"),
    ("POST", "/api/users"),
}


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args, **kwargs):
        return None


def proxy_auth(handler, path):
    method = handler.command

    is_profile = (
        method == "GET"
        and re.fullmatch(r"/api/users/[0-9]+", path)
    )

    is_auction_detail = (
        method == "GET"
        and re.fullmatch(
            r"/api/auctions/[0-9]+(?:/images)?",
            path
        )
    )

    is_auction_action = (
        method == "POST"
        and re.fullmatch(
            r"/api/auctions/[0-9]+/(bids|buy-now|images)",
            path
        )
    )

    is_admin_action = (
        method == "PATCH"
        and re.fullmatch(
            r"/api/admin/users/[0-9]+/(block|unblock)",
            path
        )
    )

    if (
        (method, path) not in ALLOWED_ROUTES
        and not is_profile
        and not is_auction_detail
        and not is_auction_action
        and not is_admin_action
    ):
        return False

    if handler.headers.get("Host") not in (
        f"localhost:{handler.server.server_port}",
        f"127.0.0.1:{handler.server.server_port}",
    ):
        handler.send_error(403)
        return True

    if method in ("POST", "DELETE", "PATCH"):
        origin = handler.headers.get("Origin")

        expected_origin = (
            "http://" + handler.headers["Host"]
        )

        if origin != expected_origin:
            handler.send_error(403)
            return True

    headers = {}

    for name in (
        "Cookie",
        "Content-Type",
        "X-CSRF-TOKEN",
        "Accept",
    ):
        value = handler.headers.get(name)

        if value:
            headers[name] = value

    body = None

    bodyless_patch = (
        method == "PATCH"
        and path.endswith("/unblock")
    )

    if bodyless_patch:
        if handler.headers.get("Content-Length", "0") != "0":
            handler.send_error(400)
            return True

    if method in ("POST", "PATCH") and not bodyless_patch:
        try:
            length = int(
                handler.headers.get("Content-Length", "0")
            )
        except ValueError:
            handler.send_error(400)
            return True

        is_image_upload = bool(
            re.fullmatch(
                r"/api/auctions/[0-9]+/images",
                path
            )
        )

        max_length = (
            5 * 1024 * 1024
            if is_image_upload
            else 16384
        )

        if length <= 0:
            handler.send_error(400)
            return True

        if length > max_length:
            handler.send_error(413)
            return True

        allowed_types = (
            ("image/png", "image/jpeg")
            if is_image_upload
            else ("application/json",)
        )

        if handler.headers.get_content_type() not in allowed_types:
            handler.send_error(415)
            return True

        body = handler.rfile.read(length)

        if len(body) != length:
            handler.send_error(400)
            return True

    target = API + path

    if method == "GET" and path == "/api/auctions":
        query = urlsplit(handler.path).query

        if query:
            target += "?" + query

    request = urllib.request.Request(
        target,
        data=body,
        headers=headers,
        method=method,
    )

    opener = urllib.request.build_opener(
        urllib.request.ProxyHandler({}),
        NoRedirect(),
    )

    try:
        try:
            response = opener.open(
                request, timeout=15
            )
        except urllib.error.HTTPError as error:
            response = error

        with response:
            content = response.read()

            handler.send_response(response.code)

            for name in (
                "Content-Type",
                "Set-Cookie",
                "Retry-After",
            ):
                for value in response.headers.get_all(
                    name, []
                ):
                    handler.send_header(name, value)

            handler.send_header(
                "Cache-Control", "no-store"
            )

            handler.send_header(
                "Content-Length", str(len(content))
            )

            handler.end_headers()

            if content:
                handler.wfile.write(content)

    except (OSError, urllib.error.URLError):
        handler.send_error(502, "API unavailable")

    return True
