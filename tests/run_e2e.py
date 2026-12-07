import http.server
import json
import subprocess
import sys
import threading
import urllib.parse


class MockDrComState:
    online = False
    account = ""


class MockDrComHandler(http.server.BaseHTTPRequestHandler):
    def log_message(self, format, *args):
        pass

    def _send_jsonp(self, callback, payload):
        body = f"{callback}({json.dumps(payload, ensure_ascii=False)})".encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type", "application/javascript; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        parsed = urllib.parse.urlparse(self.path)
        params = urllib.parse.parse_qs(parsed.query, keep_blank_values=True)
        cb = params.get("callback", ["dr1003"])[0]

        if parsed.path == "/drcom/chkstatus":
            if MockDrComState.online:
                self._send_jsonp(cb, {
                    "result": 1,
                    "uid": MockDrComState.account,
                    "v46ip": "10.10.20.30",
                })
            else:
                self._send_jsonp(cb, {"result": 0})
            return

        if parsed.path == "/drcom/login":
            user = params.get("DDDDD", [""])[0]
            pwd = params.get("upass", [""])[0]
            r3 = params.get("R3", [""])[0]
            v = params.get("v", [""])[0]
            if user == "2025000001" and pwd == "a&b=c#d%e+123" and r3 == "2" and v == "4822":
                MockDrComState.online = True
                MockDrComState.account = user
                self._send_jsonp(cb, {"result": 1, "uid": user})
            else:
                self._send_jsonp(cb, {"result": 0, "msga": "ldap auth error", "ret_code": 1})
            return

        if parsed.path == "/drcom/logout":
            MockDrComState.online = False
            MockDrComState.account = ""
            self._send_jsonp(cb, {"result": 1})
            return

        self.send_response(404)
        self.end_headers()


def main():
    if len(sys.argv) < 2:
        print("Usage: run_e2e.py <TestHarness.exe>")
        sys.exit(2)

    server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), MockDrComHandler)
    port = server.server_address[1]
    t = threading.Thread(target=server.serve_forever, daemon=True)
    t.start()

    try:
        proc = subprocess.run([sys.argv[1], f"127.0.0.1:{port}"], capture_output=True, text=True)
        print(proc.stdout, end="")
        if proc.stderr:
            print(proc.stderr, end="", file=sys.stderr)
        sys.exit(proc.returncode)
    finally:
        server.shutdown()
        server.server_close()


if __name__ == "__main__":
    main()
