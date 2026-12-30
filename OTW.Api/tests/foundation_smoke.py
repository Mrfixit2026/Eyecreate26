import json
import os
import socket
import subprocess
import tempfile
import time
import unittest
import urllib.error
import urllib.request


class FoundationSmokeTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp_directory = tempfile.TemporaryDirectory(prefix="otw-smoke-")
        cls.bootstrap_token = "local-smoke-bootstrap-token-with-32-bytes"
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            cls.port = sock.getsockname()[1]

        cls.base_url = f"http://127.0.0.1:{cls.port}"
        cls.environment = os.environ | {
            "OTW_DATABASE_PROVIDER": "sqlite",
            "OTW_DATABASE_PATH": os.path.join(cls.temp_directory.name, "otw.db"),
            "OTW_BOOTSTRAP_TOKEN": cls.bootstrap_token,
            "ASPNETCORE_ENVIRONMENT": "Development",
        }
        cls.server = subprocess.Popen(
            [
                "dotnet",
                "run",
                "--no-build",
                "-c",
                "Release",
                "--project",
                "OTW.Api",
                "--urls",
                cls.base_url,
            ],
            cwd=os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..")),
            env=cls.environment,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
        )
        for _ in range(80):
            try:
                status, _ = cls.request("/health")
                if status == 200:
                    break
                time.sleep(0.25)
            except urllib.error.URLError:
                if cls.server.poll() is not None:
                    raise RuntimeError("API process exited before becoming healthy")
                time.sleep(0.25)
        else:
            raise RuntimeError("API did not become healthy")

    @classmethod
    def tearDownClass(cls):
        cls.server.terminate()
        try:
            cls.server.wait(timeout=10)
        except subprocess.TimeoutExpired:
            cls.server.kill()
            cls.server.wait()
        cls.temp_directory.cleanup()

    @classmethod
    def client(cls):
        return urllib.request.build_opener(urllib.request.HTTPCookieProcessor())

    @classmethod
    def request(cls, path, method="GET", payload=None, opener=None, headers=None, base_url=None):
        data = None if payload is None else json.dumps(payload).encode()
        request = urllib.request.Request(
            (base_url or cls.base_url) + path,
            data=data,
            method=method,
        )
        if data is not None:
            request.add_header("Content-Type", "application/json")
        for name, value in (headers or {}).items():
            request.add_header(name, value)
        try:
            with (opener or urllib.request.build_opener()).open(request, timeout=5) as response:
                body = response.read()
                return response.status, json.loads(body) if body else None
        except urllib.error.HTTPError as error:
            body = error.read()
            return error.code, json.loads(body) if body else None

    def test_bootstrap_roles_and_tenant_isolation(self):
        platform_credentials = {
            "administratorName": "Platform Admin",
            "email": "platform@example.test",
            "password": "Platform-Password-123!",
        }
        self.assertEqual(self.request("/api/schools")[0], 401)
        self.assertEqual(self.request("/api/bootstrap", "POST", platform_credentials)[0], 401)
        self.assertEqual(
            self.request(
                "/api/bootstrap",
                "POST",
                platform_credentials,
                headers={"X-OTW-Bootstrap-Token": self.bootstrap_token},
            )[0],
            201,
        )
        self.assertEqual(
            self.request(
                "/api/bootstrap",
                "POST",
                platform_credentials,
                headers={"X-OTW-Bootstrap-Token": self.bootstrap_token},
            )[0],
            409,
        )

        platform = self.client()
        self.assertEqual(
            self.request(
                "/api/auth/login",
                "POST",
                {
                    "email": platform_credentials["email"],
                    "password": platform_credentials["password"],
                },
                platform,
            )[0],
            200,
        )

        def create_district(name, email):
            return self.request(
                "/api/organizations",
                "POST",
                {
                    "name": name,
                    "administratorName": f"{name} Admin",
                    "administratorEmail": email,
                    "administratorPassword": "District-Password-123!",
                },
                platform,
            )

        status_a, district_a = create_district("North District", "north@example.test")
        status_b, district_b = create_district("South District", "south@example.test")
        self.assertEqual(status_a, 201)
        self.assertEqual(status_b, 201)

        north = self.client()
        self.assertEqual(
            self.request(
                "/api/auth/login",
                "POST",
                {"email": "north@example.test", "password": "District-Password-123!"},
                north,
            )[0],
            200,
        )
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            second_port = sock.getsockname()[1]
        second_base_url = f"http://127.0.0.1:{second_port}"
        second_environment = self.environment.copy()
        second_environment.pop("OTW_BOOTSTRAP_TOKEN")
        second_server = subprocess.Popen(
            [
                "dotnet",
                "run",
                "--no-build",
                "-c",
                "Release",
                "--project",
                "OTW.Api",
                "--urls",
                second_base_url,
            ],
            cwd=os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..")),
            env=second_environment,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
        )
        try:
            for _ in range(80):
                try:
                    status, _ = self.request("/health", base_url=second_base_url)
                    if status == 200:
                        break
                    time.sleep(0.25)
                except urllib.error.URLError:
                    if second_server.poll() is not None:
                        raise RuntimeError("Second API process exited before becoming healthy")
                    time.sleep(0.25)
            else:
                raise RuntimeError("Second API instance did not become healthy")
            self.assertEqual(
                self.request("/api/auth/me", opener=north, base_url=second_base_url)[0],
                200,
            )
            self.assertEqual(
                self.request(
                    "/api/bootstrap",
                    "POST",
                    platform_credentials,
                    base_url=second_base_url,
                )[0],
                503,
            )
        finally:
            second_server.terminate()
            try:
                second_server.wait(timeout=10)
            except subprocess.TimeoutExpired:
                second_server.kill()
                second_server.wait()

        self.assertEqual(
            self.request("/api/schools", "POST", {"name": "Oak Elementary"}, north)[0],
            201,
        )
        self.assertEqual(
            self.request("/api/schools", "POST", {"name": "Oak Elementary"}, north)[0],
            409,
        )
        self.assertEqual(
            self.request("/api/organizations", "POST", {
                "name": "Forbidden District",
                "administratorName": "Nope",
                "administratorEmail": "nope@example.test",
                "administratorPassword": "District-Password-123!",
            }, north)[0],
            403,
        )

        south = self.client()
        self.assertEqual(
            self.request(
                "/api/auth/login",
                "POST",
                {"email": "south@example.test", "password": "District-Password-123!"},
                south,
            )[0],
            200,
        )
        self.assertEqual(
            self.request("/api/organizations/current", opener=south)[1]["id"],
            district_b["id"],
        )
        self.assertEqual(
            self.request(
                f"/api/schools?organization_id={district_a['id']}",
                opener=south,
            )[1],
            [],
        )

        self.assertEqual(
            self.request(
                "/api/auth/login",
                "POST",
                {"email": "south@example.test", "password": "wrong-password"},
                self.client(),
            )[0],
            401,
        )
        self.assertEqual(self.request("/api/auth/logout", "POST", opener=south)[0], 204)
        self.assertEqual(self.request("/api/auth/me", opener=south)[0], 401)


if __name__ == "__main__":
    unittest.main()
