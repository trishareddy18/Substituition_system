import io
import os
import time
import zipfile
import subprocess
import concurrent.futures
import jwt
import httpx
import pymysql
import pytest

BASE_DIR = "/Users/trishanreddy/Documents/SE/SmartClassSubstitution"
MYSQL_DATADIR = "/tmp/mysql_smartsub_p4"
MYSQL_SOCK = "/tmp/mysql_smartsub_p4.sock"

TEST_JWT_SECRET = "TestRuntimeJwtSecretKeyAtLeast32CharsLong_2026!"
TEST_INTERNAL_KEY = "TestRuntimeInternalServiceKey_2026!"
API_URL = "http://127.0.0.1:5100"
PY_URL = "http://127.0.0.1:8000"
WEB_URL = "http://127.0.0.1:5200"


def wait_for_http(url: str, timeout: int = 25):
    start = time.time()
    while time.time() - start < timeout:
        try:
            r = httpx.get(url, timeout=2.0)
            if r.status_code < 500:
                return
        except Exception:
            pass
        time.sleep(0.4)
    raise RuntimeError(f"Service {url} failed to start within {timeout}s")


@pytest.fixture(scope="session")
def env_vars():
    env = os.environ.copy()
    env["DOTNET_CLI_HOME"] = "/tmp"
    env["HOME"] = "/tmp"
    env["DB_CONNECTION_STRING"] = "Server=127.0.0.1;Port=3306;Database=smart_substitution_db;User=root;Password=;"
    env["DATABASE_URL"] = "mysql+pymysql://root:@127.0.0.1:3306/smart_substitution_db?charset=utf8mb4"
    env["JWT_SECRET_KEY"] = TEST_JWT_SECRET
    env["INTERNAL_API_KEY"] = TEST_INTERNAL_KEY
    env["ALLOWED_ORIGINS"] = "http://127.0.0.1:5200,http://localhost:5200"
    return env


@pytest.fixture(scope="session")
def stack(env_vars):
    os.system(f"rm -rf {MYSQL_DATADIR} && mkdir -p {MYSQL_DATADIR}")
    subprocess.run(
        ["/opt/homebrew/bin/mysqld", "--initialize-insecure", f"--datadir={MYSQL_DATADIR}"],
        check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL
    )
    mysqld = subprocess.Popen(
        ["/opt/homebrew/bin/mysqld", f"--datadir={MYSQL_DATADIR}", "--port=3306", "--bind-address=127.0.0.1", f"--socket={MYSQL_SOCK}"],
        stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL
    )
    for _ in range(30):
        try:
            c = pymysql.connect(host="127.0.0.1", port=3306, user="root")
            c.close()
            break
        except Exception:
            time.sleep(0.4)
    else:
        mysqld.kill()
        raise RuntimeError("MySQL failed to start")

    for sql_file in ["schema.sql", "sample_data.sql"]:
        with open(os.path.join(BASE_DIR, "database", sql_file)) as f:
            subprocess.run(["mysql", "-h", "127.0.0.1", "-P", "3306", "-u", "root"], stdin=f, check=True)

    py_proc = subprocess.Popen(
        ["python3", "-m", "uvicorn", "main:app", "--host", "127.0.0.1", "--port", "8000"],
        cwd=os.path.join(BASE_DIR, "python_service"), env=env_vars,
        stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL
    )
    wait_for_http(f"{PY_URL}/health")

    api_proc = subprocess.Popen(
        ["dotnet", "run", "--no-build", "--urls", API_URL],
        cwd=os.path.join(BASE_DIR, "backend"), env=env_vars,
        stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL
    )
    wait_for_http(f"{API_URL}/health")

    web_proc = subprocess.Popen(
        ["dotnet", "run", "--no-build", "--urls", WEB_URL],
        cwd=os.path.join(BASE_DIR, "frontend"), env=env_vars,
        stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL
    )
    wait_for_http(f"{WEB_URL}/Account/Login")

    ctx = {"mysqld": mysqld, "py": py_proc, "api": api_proc, "web": web_proc, "env": env_vars}
    yield ctx

    for p in (ctx["web"], ctx["api"], ctx["py"], ctx["mysqld"]):
        try:
            p.terminate()
            p.wait(timeout=4)
        except Exception:
            try:
                p.kill()
            except Exception:
                pass


def login_api(u: str, p: str):
    r = httpx.post(f"{API_URL}/api/auth/login", json={"username": u, "password": p}, timeout=5)
    assert r.status_code == 200, f"Login failed for {u}: {r.text}"
    return r.json()


def hdr(auth):
    return {"Authorization": f"Bearer {auth['token']}"}


def db_conn():
    return pymysql.connect(host="127.0.0.1", port=3306, user="root", database="smart_substitution_db")


# 1. AUTHENTICATION TESTS
class TestAuthentication:
    def test_role_logins_and_mvc_cookie_session(self, stack):
        for u, p, role in [("admin", "Admin@123", "ADMIN"), ("kumar", "Teacher@123", "TEACHER"), ("student01", "Student@123", "STUDENT")]:
            data = login_api(u, p)
            assert data["role"] == role
            assert len(data["token"]) > 20

        # MVC Login + Logout
        with httpx.Client(base_url=WEB_URL, follow_redirects=False) as client:
            r = client.get("/Account/Login")
            assert r.status_code == 200
            r_post = client.post("/Account/Login", data={"username": "admin", "password": "Admin@123"})
            assert r_post.status_code in (302, 303)
            r_out = client.post("/Account/Logout")
            assert r_out.status_code in (302, 303)

    def test_invalid_login_and_bruteforce_lockout(self, stack):
        for _ in range(5):
            r = httpx.post(f"{API_URL}/api/auth/login", json={"username": "bruteforce_target", "password": "WrongPassword"})
            assert r.status_code == 401
        r_locked = httpx.post(f"{API_URL}/api/auth/login", json={"username": "bruteforce_target", "password": "WrongPassword"})
        assert r_locked.status_code == 429


# 2. AUTHORIZATION & SECURITY REGRESSION TESTS
class TestAuthorizationAndSecurity:
    def test_role_boundaries_and_idor(self, stack):
        kumar = login_api("kumar", "Teacher@123")
        student = login_api("student01", "Student@123")

        assert httpx.get(f"{API_URL}/api/admin/dashboard-stats", headers=hdr(student)).status_code == 403
        assert httpx.get(f"{API_URL}/api/admin/dashboard-stats", headers=hdr(kumar)).status_code == 403
        assert httpx.get(f"{API_URL}/api/teacher/dashboard", headers=hdr(student)).status_code == 403
        assert httpx.get(f"{API_URL}/api/reports/analytics", headers=hdr(kumar)).status_code == 403

        # IDOR checks
        assert httpx.get(f"{API_URL}/api/timetable?teacherId=2", headers=hdr(kumar)).status_code == 403
        assert httpx.get(f"{API_URL}/api/timetable?classId=2", headers=hdr(student)).status_code == 403
        assert httpx.get(f"{API_URL}/api/timetable", headers=hdr(kumar)).status_code == 200
        assert httpx.get(f"{API_URL}/api/timetable", headers=hdr(student)).status_code == 200

    def test_jwt_signalr_sqli_and_python_auth(self, stack):
        admin = login_api("admin", "Admin@123")
        assert httpx.get(f"{API_URL}/api/auth/me", headers={"Authorization": "Bearer bad.jwt.token"}).status_code == 401

        expired = jwt.encode(
            {"sub": "1", "role": "ADMIN", "exp": int(time.time()) - 15, "iss": "SmartClassSubstitution.Api", "aud": "SmartClassSubstitution.Client"},
            TEST_JWT_SECRET, algorithm="HS256"
        )
        assert httpx.get(f"{API_URL}/api/auth/me", headers={"Authorization": f"Bearer {expired}"}).status_code == 401

        assert httpx.get(f"{API_URL}/hubs/notifications/negotiate?negotiateVersion=1").status_code == 401
        assert httpx.post(f"{PY_URL}/api/engine/planned-absence", json={"teacher_id": 1, "absence_date": "2026-12-07"}).status_code == 401
        assert httpx.get(f"{API_URL}/api/reports/history?search='; DROP TABLE Users; --", headers=hdr(admin)).status_code == 200


# 3. ADMIN & TIMETABLE MANAGEMENT TESTS
class TestAdminAndTimetable:
    def test_admin_crud_and_upload_validation(self, stack):
        admin = login_api("admin", "Admin@123")
        assert httpx.get(f"{API_URL}/api/admin/teachers", headers=hdr(admin)).status_code == 200
        assert httpx.get(f"{API_URL}/api/admin/students", headers=hdr(admin)).status_code == 200
        assert httpx.get(f"{API_URL}/api/admin/departments", headers=hdr(admin)).status_code == 200
        assert httpx.get(f"{API_URL}/api/admin/classes", headers=hdr(admin)).status_code == 200
        assert httpx.get(f"{API_URL}/api/admin/subjects", headers=hdr(admin)).status_code == 200

        # Invalid file upload checks
        assert httpx.post(f"{API_URL}/api/timetable/upload", files={"file": ("bad.exe", b"MZ\x90", "application/octet-stream")}, headers=hdr(admin)).status_code == 400
        assert httpx.post(f"{API_URL}/api/timetable/upload", files={"file": ("bad.xlsx", b"NOTZIP", "application/octet-stream")}, headers=hdr(admin)).status_code == 400


# 4. AVAILABILITY & PLANNED SUBSTITUTION TESTS
class TestAvailabilityAndPlanned:
    def test_planned_absence_and_availability(self, stack):
        admin = login_api("admin", "Admin@123")
        kumar = login_api("kumar", "Teacher@123")

        r_avail = httpx.get(f"{API_URL}/api/admin/availability?date=2026-12-07&periodNumber=1", headers=hdr(admin))
        assert r_avail.status_code == 200
        avail_ids = [t["teacher_id"] for t in r_avail.json()["available_teachers"]]
        assert 1 not in avail_ids  # Kumar is scheduled in Period 1

        r_abs = httpx.post(
            f"{API_URL}/api/teacher/planned-absence",
            json={"absenceDate": "2026-12-07", "reason": "Conference"},
            headers=hdr(kumar), timeout=10
        ).json()
        assert r_abs["success"] is True
        assert len(r_abs["requests"]) == 4

        # Duplicate planned absence rejected
        r_dup = httpx.post(
            f"{API_URL}/api/teacher/planned-absence",
            json={"absenceDate": "2026-12-07", "reason": "Duplicate"},
            headers=hdr(kumar), timeout=10
        ).json()
        assert r_dup["success"] is False


# 5. FCFS CONCURRENCY STRESS TESTS (2, 5, 10 TEACHERS + EXPIRATION)
class TestFCFSConcurrencyStress:
    def _create_req(self, teacher_auth, date_str, period):
        r = httpx.post(
            f"{API_URL}/api/teacher/emergency-substitution",
            json={"substitutionDate": date_str, "periodNumber": period, "reason": "Stress test"},
            headers=hdr(teacher_auth), timeout=10
        ).json()
        assert r["success"] is True, r
        return r["request_id"]

    def _accept(self, auth, req_id):
        return httpx.post(f"{API_URL}/api/teacher/requests/{req_id}/accept", headers=hdr(auth), timeout=10).json()

    def test_2_teachers_simultaneous(self, stack):
        kumar = login_api("kumar", "Teacher@123")
        rahul = login_api("rahul", "Teacher@123")
        arjun = login_api("arjun", "Teacher@123")
        req_id = self._create_req(kumar, "2026-12-08", 1)

        with concurrent.futures.ThreadPoolExecutor(max_workers=2) as pool:
            res = [f.result() for f in [pool.submit(self._accept, rahul, req_id), pool.submit(self._accept, arjun, req_id)]]
        assert sum(1 for x in res if x.get("success")) == 1
        assert sum(1 for x in res if x.get("status") == "ALREADY_ASSIGNED") == 1

    def test_5_teachers_simultaneous(self, stack):
        kumar = login_api("kumar", "Teacher@123")
        req_id = self._create_req(kumar, "2026-12-09", 1)
        # Free teachers in Period 1: rahul, arjun, vikram, karthik, divya
        contenders = [login_api(u, "Teacher@123") for u in ["rahul", "arjun", "vikram", "karthik", "divya"]]

        with concurrent.futures.ThreadPoolExecutor(max_workers=5) as pool:
            futs = [pool.submit(self._accept, c, req_id) for c in contenders]
            res = [f.result() for f in futs]
        assert sum(1 for x in res if x.get("success")) == 1
        assert sum(1 for x in res if not x.get("success")) == 4

    def test_10_teachers_simultaneous_and_repeated(self, stack):
        kumar = login_api("kumar", "Teacher@123")
        req_id = self._create_req(kumar, "2026-12-10", 1)
        all_teachers = [login_api(u, "Teacher@123") for u in ["priya", "rahul", "sneha", "arjun", "meera", "vikram", "ananya", "karthik", "divya"]]
        # 10 concurrent requests (including a repeated request from rahul)
        contenders = all_teachers + [all_teachers[1]]

        with concurrent.futures.ThreadPoolExecutor(max_workers=10) as pool:
            futs = [pool.submit(self._accept, c, req_id) for c in contenders]
            res = [f.result() for f in futs]
        assert sum(1 for x in res if x.get("success")) == 1
        assert sum(1 for x in res if not x.get("success")) == 9

    def test_acceptance_after_expiration(self, stack):
        kumar = login_api("kumar", "Teacher@123")
        rahul = login_api("rahul", "Teacher@123")
        req_id = self._create_req(kumar, "2026-12-11", 1)

        # Force expiration in DB
        c = db_conn()
        with c.cursor() as cur:
            cur.execute("UPDATE Substitution_Requests SET reminder_sent=1, expires_at='2020-01-01 00:00:00' WHERE id=%s", (req_id,))
        c.commit()
        c.close()

        r = self._accept(rahul, req_id)
        assert r["success"] is False
        assert r["status"] == "EXPIRED"


# 6. EMERGENCY, RE-SUBSTITUTION & MANUAL OVERRIDE TESTS
class TestEmergencyAndResubstitution:
    def test_resubstitution_and_admin_override(self, stack):
        admin = login_api("admin", "Admin@123")
        kumar = login_api("kumar", "Teacher@123")
        rahul = login_api("rahul", "Teacher@123")
        arjun = login_api("arjun", "Teacher@123")

        r_emg = httpx.post(
            f"{API_URL}/api/teacher/emergency-substitution",
            json={"substitutionDate": "2026-12-12", "periodNumber": 1, "reason": "Urgent"},
            headers=hdr(kumar), timeout=10
        ).json()
        assert r_emg["success"] is True
        req_id = r_emg["request_id"]

        assert httpx.post(f"{API_URL}/api/teacher/requests/{req_id}/accept", headers=hdr(rahul)).json()["success"] is True
        dash = httpx.get(f"{API_URL}/api/teacher/dashboard?date=2026-12-12", headers=hdr(rahul)).json()
        assign_id = [a["assignmentId"] for a in dash["acceptedSubstitutions"] if a["substitutionDate"] == "2026-12-12"][0]

        r_resub = httpx.post(f"{API_URL}/api/teacher/resubstitution", json={"assignmentId": assign_id, "reason": "Emergency"}, headers=hdr(rahul)).json()
        assert r_resub["success"] is True
        new_rid = r_resub["new_request_id"]

        # Original (kumar) & previous sub (rahul) cannot accept
        assert httpx.post(f"{API_URL}/api/teacher/requests/{new_rid}/accept", headers=hdr(rahul)).json()["success"] is False
        assert httpx.post(f"{API_URL}/api/teacher/requests/{new_rid}/accept", headers=hdr(arjun)).json()["success"] is True

        # Admin override
        r_ov = httpx.post(f"{API_URL}/api/admin/substitution-requests/{new_rid}/manual-assign", json={"newTeacherId": 10, "isOverride": True}, headers=hdr(admin)).json()
        assert r_ov["success"] is True


# 7. DATA INTEGRITY & NOTIFICATION RELIABILITY TESTS
class TestIntegrityAndNotifications:
    def test_notifications_and_db_integrity(self, stack):
        student = login_api("student01", "Student@123")
        n_before = httpx.get(f"{API_URL}/api/notification", headers=hdr(student)).json()
        assert n_before["unreadCount"] > 0
        first_id = n_before["notifications"][0]["id"]
        assert httpx.post(f"{API_URL}/api/notification/{first_id}/read", headers=hdr(student)).status_code == 200
        n_after = httpx.get(f"{API_URL}/api/notification", headers=hdr(student)).json()
        assert n_after["unreadCount"] == n_before["unreadCount"] - 1

        c = db_conn()
        with c.cursor() as cur:
            # Master timetable intact
            cur.execute("SELECT teacher_id FROM Timetables WHERE class_id=1 AND day_of_week='Monday' AND period_number=1")
            assert cur.fetchone()[0] == 1
            # Zero duplicate active assignments per class/date/period
            cur.execute("""
                SELECT class_id, substitution_date, period_number, COUNT(*) cnt
                FROM Substitution_Assignments WHERE assignment_status='ASSIGNED'
                GROUP BY class_id, substitution_date, period_number HAVING cnt > 1
            """)
            assert cur.fetchall() == ()
            # Zero teacher overlapping assignments
            cur.execute("""
                SELECT substitute_teacher_id, substitution_date, period_number, COUNT(*) cnt
                FROM Substitution_Assignments WHERE assignment_status='ASSIGNED'
                GROUP BY substitute_teacher_id, substitution_date, period_number HAVING cnt > 1
            """)
            assert cur.fetchall() == ()
        c.close()


# 8. ANALYTICS, REPORT ACCURACY & EXPORT TESTS
class TestAnalyticsAndExports:
    def test_kpis_charts_and_exports(self, stack):
        admin = login_api("admin", "Admin@123")
        stats = httpx.get(f"{API_URL}/api/admin/dashboard-stats", headers=hdr(admin)).json()
        c = db_conn()
        with c.cursor() as cur:
            cur.execute("SELECT COUNT(*), SUM(status='ASSIGNED'), SUM(status='PENDING') FROM Substitution_Requests")
            tot, ass, pend = cur.fetchone()
        c.close()
        assert stats["totalSubstitutions"] == tot
        assert stats["successfulSubstitutions"] == int(ass)
        assert stats["pendingRequests"] == int(pend)

        r_xlsx = httpx.get(f"{API_URL}/api/reports/export/excel", headers=hdr(admin), timeout=10)
        assert r_xlsx.status_code == 200 and r_xlsx.content[:2] == b"PK"
        r_pdf = httpx.get(f"{API_URL}/api/reports/export/pdf", headers=hdr(admin), timeout=10)
        assert r_pdf.status_code == 200 and r_pdf.content[:5] == b"%PDF-"


# 9. PERFORMANCE BENCHMARKS (MEASURED)
class TestPerformanceBenchmarks:
    def test_measured_latencies(self, stack):
        admin = login_api("admin", "Admin@123")
        kumar = login_api("kumar", "Teacher@123")
        student = login_api("student01", "Student@123")

        def measure(fn):
            t0 = time.perf_counter()
            r = fn()
            ms = round((time.perf_counter() - t0) * 1000, 2)
            assert r.status_code == 200
            return ms

        t_dash = measure(lambda: httpx.get(f"{API_URL}/api/admin/dashboard-stats", headers=hdr(admin)))
        t_tt = measure(lambda: httpx.get(f"{API_URL}/api/timetable", headers=hdr(student)))
        t_avail = measure(lambda: httpx.get(f"{API_URL}/api/admin/availability?date=2026-12-07&periodNumber=3", headers=hdr(admin)))
        t_notif = measure(lambda: httpx.get(f"{API_URL}/api/notification", headers=hdr(kumar)))
        t_rep = measure(lambda: httpx.get(f"{API_URL}/api/reports/analytics", headers=hdr(admin)))

        # Measure FCFS assignment processing time
        r_emg = httpx.post(
            f"{API_URL}/api/teacher/emergency-substitution",
            json={"substitutionDate": "2026-12-14", "periodNumber": 1, "reason": "Perf test"},
            headers=hdr(kumar), timeout=10
        ).json()
        rid = r_emg["request_id"]
        divya = login_api("divya", "Teacher@123")
        t0 = time.perf_counter()
        r_acc = httpx.post(f"{API_URL}/api/teacher/requests/{rid}/accept", headers=hdr(divya), timeout=10)
        t_fcfs = round((time.perf_counter() - t0) * 1000, 2)
        assert r_acc.status_code == 200 and r_acc.json()["success"] is True

        print(f"\n[PERF] Dashboard={t_dash}ms | Timetable={t_tt}ms | Availability={t_avail}ms | FCFS={t_fcfs}ms | Notifications={t_notif}ms | Analytics={t_rep}ms")


# 10. FAILURE SCENARIO TESTS (PYTHON DOWN, API DOWN)
class TestFailureScenarios:
    def test_python_down_returns_503_and_mvc_handles_api_down(self, stack):
        admin = login_api("admin", "Admin@123")
        # Stop Python engine temporarily
        stack["py"].terminate()
        stack["py"].wait(timeout=5)
        r_503 = httpx.get(f"{API_URL}/api/admin/availability?date=2026-12-07&periodNumber=1", headers=hdr(admin), timeout=10)
        assert r_503.status_code == 503
        assert "temporarily unavailable" in r_503.json()["message"].lower()

        # Restart Python engine
        stack["py"] = subprocess.Popen(
            ["python3", "-m", "uvicorn", "main:app", "--host", "127.0.0.1", "--port", "8000"],
            cwd=os.path.join(BASE_DIR, "python_service"), env=stack["env"],
            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL
        )
        wait_for_http(f"{PY_URL}/health")

        # Stop .NET Web API temporarily and verify MVC handles gracefully without 500 crash
        stack["api"].terminate()
        stack["api"].wait(timeout=5)
        r_mvc = httpx.post(f"{WEB_URL}/Account/Login", data={"username": "admin", "password": "Admin@123"}, timeout=10)
        assert r_mvc.status_code == 200
        assert "unavailable" in r_mvc.text.lower()
