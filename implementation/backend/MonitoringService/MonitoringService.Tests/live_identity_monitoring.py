"""Live HTTP and Kafka checks for an isolated test deployment.

Set TEST_IDENTITY_URL, TEST_MONITORING_URL, TEST_CREATION_URL, TEST_SESSIONS_URL,
TEST_TAKING_URL, TEST_TEACHER_CODE, TEST_MONITORING_PRIVATE_KEY, TEST_KAFKA_CONTAINER
and TEST_KAFKA_BOOTSTRAP. Use an isolated stack with the default monitoring buffer.
Only negative token tests use a fixture signing key. Positive cases use real attempts.
"""

import base64
import concurrent.futures
import datetime
import json
import os
import pathlib
import subprocess
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid

IDENTITY = os.environ["TEST_IDENTITY_URL"].rstrip("/")
MONITORING = os.environ["TEST_MONITORING_URL"].rstrip("/")
CREATION = os.environ["TEST_CREATION_URL"].rstrip("/")
SESSIONS = os.environ["TEST_SESSIONS_URL"].rstrip("/")
TAKING = os.environ["TEST_TAKING_URL"].rstrip("/")
CONTAINER = os.environ["TEST_KAFKA_CONTAINER"]
KAFKA = os.environ["TEST_KAFKA_BOOTSTRAP"]


def uid():
    return str(uuid.uuid4())


def now():
    return datetime.datetime.now(datetime.timezone.utc)


def call(base, path, status, *, data=None, token=None, method=None):
    headers = {"Accept": "application/json"}
    if data is not None:
        headers["Content-Type"] = "application/json"
    if token is not None:
        headers["Authorization"] = f"Bearer {token}"
    request = urllib.request.Request(
        base + path,
        headers=headers, method=method,
        data=None if data is None else json.dumps(data).encode(),
    )
    try:
        response = urllib.request.urlopen(request, timeout=10)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        payload = json.load(response)
        expected = status if isinstance(status, tuple) else (status,)
        assert response.status in expected, (
            path, response.status, payload.get("errKey"), payload.get("fields"),
        )
        assert payload["isOk"] == (response.status < 400)
        return response.status, payload


def poll(check, description, timeout=45):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        value = check()
        if value:
            return value
        time.sleep(0.15)
    raise AssertionError(f"Timed out waiting for {description}")


def signed_monitoring_token(attempt, session, student, *, expires_in=180, audience="MonitoringService"):
    def encode(data):
        return base64.urlsafe_b64encode(data).rstrip(b"=")

    issued_at = int(time.time())
    header = encode(json.dumps({"alg": "RS256", "typ": "JWT"}).encode())
    claims = encode(json.dumps({
        "iss": "TestTakingService", "aud": audience, "nbf": issued_at - 60,
        "exp": issued_at + expires_in, "attemptId": attempt, "sessionId": session,
        "studentId": student,
    }).encode())
    token = header + b"." + claims
    key = pathlib.Path(os.environ["TEST_MONITORING_PRIVATE_KEY"])
    signature = subprocess.run(
        ["openssl", "dgst", "-sha256", "-sign", str(key)], input=token,
        check=True, stdout=subprocess.PIPE,
    ).stdout
    return (token + b"." + encode(signature)).decode()


def kafka_tool(name, topic, *options, data=None):
    return subprocess.run(
        ["docker", "exec", "-i", CONTAINER, f"/opt/kafka/bin/kafka-{name}.sh",
         "--bootstrap-server", KAFKA, "--topic", topic, *options],
        input=data, capture_output=True, text=True, timeout=25,
    )


def read_topic(topic):
    result = kafka_tool("console-consumer", topic, "--from-beginning", "--timeout-ms",
                        "4000", "--property", "print.key=true")
    return [tuple(line.split("\t", 1)) for line in result.stdout.splitlines() if "\t" in line]


def check_identity():
    suffix = uuid.uuid4().hex[:12]
    name = {"firstName": "Анна", "lastName": "Гончарова", "middleName": "Петровна"}
    group_number = uuid.uuid4().int % 10_000
    group = f"ТЕСТ-{group_number // 100:02d}-{group_number % 100:02d}"
    password = "test-password-123"
    registration = dict(name, login=f"student-{suffix}", password=password, groupId=group.lower())
    invalid = dict(registration, login="", password="short", groupId="invalid",
                   firstName="Анна1", lastName="", middleName="А" * 101)
    _, failure = call(IDENTITY, "/register-student", 422, data=invalid)
    assert set(failure["fields"]) == {"login", "password", "groupId", "firstName", "lastName", "middleName"}
    assert all(messages and all(messages) for messages in failure["fields"].values())

    teacher_data = dict(name, login=f"owner-{suffix}", password=password)
    _, invalid_code = call(IDENTITY, "/register-teacher", 403, data=dict(teacher_data, teacherSecretCode=uid()))
    assert invalid_code["errKey"] == "InvalidTeacherCode"
    assert list(invalid_code["fields"]) == ["teacherSecretCode"] and invalid_code["fields"]["teacherSecretCode"]
    secret = os.environ["TEST_TEACHER_CODE"]
    _, owner = call(IDENTITY, "/register-teacher", 201, data=dict(teacher_data, teacherSecretCode=secret))
    _, other_teacher = call(IDENTITY, "/register-teacher", 201,
                            data=dict(teacher_data, login=f"other-{suffix}", teacherSecretCode=secret))

    with concurrent.futures.ThreadPoolExecutor(max_workers=2) as pool:
        submissions = list(pool.map(lambda value: call(IDENTITY, "/register-student", (201, 409), data=value),
                                    [registration, dict(registration, login=registration["login"].upper())]))
    assert sorted(status for status, _ in submissions) == [201, 409]
    duplicate = next(account for status, account in submissions if status == 409)
    assert duplicate["errKey"] == "LoginTaken"
    assert list(duplicate["fields"]) == ["login"] and duplicate["fields"]["login"]
    student = next(account for status, account in submissions if status == 201)
    assert student["user"]["groupId"] == group

    call(IDENTITY, "/login", 401, data={"login": registration["login"], "password": "different-password"})
    _, session = call(IDENTITY, "/login", 200,
                      data={"login": registration["login"].upper(), "password": password})
    assert session["user"] == student["user"]
    user_id = student["user"]["userId"]
    call(IDENTITY, f"/users/{user_id}", 401)
    _, profile = call(IDENTITY, f"/users/{user_id}", 200, token=other_teacher["token"])
    assert profile == {"isOk": True, **student["user"]}
    query = urllib.parse.urlencode({"q": "гончарова анна", "role": "Student", "groupId": group})
    _, directory = call(IDENTITY, f"/users?{query}", 200, token=student["token"])
    assert directory["total"] >= 1
    assert student["user"] in directory["items"]
    print("Identity HTTP registration, concurrent duplicate, login and directory passed", flush=True)
    return owner, other_teacher, student


def check_monitoring(owner, other_teacher, student):
    student_id = student["user"]["userId"]
    teacher = owner["token"]
    learner = student["token"]
    question = uid()
    _, draft = call(CREATION, "/drafts", 201, method="POST", token=teacher)
    draft_path = f"/drafts/{draft['draftTestId']}"
    content = {
        "name": "Проверка мониторинга",
        "questions": [{"questionId": question, "kind": "FreeInput", "maxPoints": 1, "content": "Напишите ответ."}],
        "structure": [{"slotId": uid(), "kind": "Fixed", "questionIds": [question]}],
        "settings": {"navigation": "FreeNavigation", "attemptDurationSeconds": 600},
    }
    _, saved = call(CREATION, draft_path + "?revision=1", 200, method="PUT", data=content, token=teacher)
    call(CREATION, draft_path + f"/publish?revision={saved['revision']}", 200, method="POST", token=teacher)
    test_id = poll(lambda: call(CREATION, draft_path, 200, token=teacher)[1]["publication"]["publishedVersion"],
                   "publication")
    _, session = call(SESSIONS, "/sessions", 201, token=teacher, data={
        "name": "Проверка журнала", "testId": test_id, "studentIds": [student_id], "groupIds": [],
        "maxAttempts": 2, "start": {"mode": "Manual"}, "end": {"mode": "Manual"},
    })
    session_id = session["sessionId"]
    call(SESSIONS, f"/sessions/{session_id}/start", 200, method="POST", token=teacher)
    poll(lambda: call(TAKING, f"/sessions/{session_id}/runtime", (200, 404), token=learner)[1].get("canStart"),
         "attempt availability")
    _, attempt = call(TAKING, "/attempts/start", 200, token=learner, data={"sessionId": session_id})
    attempt_id = attempt["attemptId"]
    session_path = f"/sessions/{session_id}/monitoring-events"
    attempt_path = f"/attempts/{attempt_id}/monitoring-events"
    poll(lambda: call(MONITORING, session_path, (200, 404), token=teacher)[0] == 200,
         "the session ownership projection")
    token = attempt["monitoringToken"]
    shared_instance = uid()

    def signal(sequence, **updates):
        value = {"eventId": uid(), "pageInstanceId": shared_instance, "sequence": sequence,
                 "occurredAt": now().isoformat(), "questionId": question,
                 "signal": {"type": "page_hidden", "visibilityState": "hidden"}}
        return dict(value, **updates)

    first = signal(1)
    body = {"events": [first, first]}
    call(MONITORING, attempt_path, 401, data=body, token=student["token"])
    expired = signed_monitoring_token(attempt_id, session_id, student_id, expires_in=-1)
    call(MONITORING, attempt_path, 401, data=body, token=expired)
    wrong_audience = signed_monitoring_token(attempt_id, session_id, student_id, audience="AnotherService")
    call(MONITORING, attempt_path, 401, data=body, token=wrong_audience)
    call(MONITORING, f"/attempts/{uid()}/monitoring-events", 403, data=body, token=token)
    invalid = signal(1, signal={"type": "window_focused", "focused": True, "durationMs": -1})
    call(MONITORING, attempt_path, 422, data={"events": [first, invalid]}, token=token)
    call(MONITORING, attempt_path, 404, token=owner["token"])

    def accept(batch):
        _, confirmation = call(MONITORING, attempt_path, 200, data={"events": batch}, token=token)
        return set(confirmation["acknowledgedEventIds"])

    with concurrent.futures.ThreadPoolExecutor(max_workers=2) as pool:
        assert list(pool.map(accept, [[first, first], [first]])) == [{first["eventId"]}] * 2

    _, collecting = call(MONITORING, attempt_path, 200, token=owner["token"])
    assert collecting["state"] == "Collecting" and len(collecting["events"]) == 1
    call(MONITORING, attempt_path, 403, token=student["token"])
    call(MONITORING, attempt_path, 404, token=other_teacher["token"])
    call(MONITORING, session_path, 404, token=other_teacher["token"])

    buffered = signal(2, signal={"type": "text_pasted", "region": "test", "text": "Да", "characterCount": 2})
    call(TAKING, f"/attempts/{attempt_id}/submit", 200, token=learner, method="POST")
    _, second = call(TAKING, "/attempts/start", 200, token=learner, data={"sessionId": session_id})
    empty_id = second["attemptId"]
    empty_path = f"/attempts/{empty_id}/monitoring-events"
    call(TAKING, f"/attempts/{empty_id}/submit", 200, token=learner, method="POST")

    def by_state(path, state):
        _, log = call(MONITORING, path, (200, 404), token=owner["token"])
        return log if log.get("state") == state else None

    poll(lambda: by_state(attempt_path, "WaitingForBufferedEvents"), "the monitoring buffer")
    late = signal(3)
    call(MONITORING, attempt_path, 409, data={"events": [late]}, token=token)
    assert accept([buffered]) == {buffered["eventId"]}
    gathered = poll(lambda: by_state(attempt_path, "Gathered"), "the attempt journal")
    empty_log = poll(lambda: by_state(empty_path, "Gathered"), "the empty attempt journal")
    assert gathered["status"] == "Ready" and gathered["eventCount"] == 2
    assert {record["eventId"] for record in gathered["events"]} == {first["eventId"], buffered["eventId"]}
    assert empty_log["eventCount"] == 0 and not empty_log["events"]
    assert accept([first]) == {first["eventId"]}

    _, first_page = call(MONITORING, f"{session_path}?limit=1", 200, token=owner["token"])
    assert first_page["nextOffset"] == 1
    assert len(first_page["items"]) == 1
    _, second_page = call(MONITORING, f"{session_path}?limit=1&offset=1", 200, token=owner["token"])
    assert second_page["nextOffset"] is None
    assert first_page["items"][0]["eventId"] != second_page["items"][0]["eventId"]
    print("Monitoring token scope, deduplication, owner access, buffer and empty journal passed", flush=True)
    return {attempt_id: 2, empty_id: 0}


def check_kafka(accounts, expected_counts):
    user_ids = {account["user"]["userId"] for account in accounts}
    users = [(key, json.loads(value)) for key, value in read_topic("NewUserAdded") if key in user_ids]
    assert len(users) == len(user_ids) and {key for key, _ in users} == user_ids
    for key, body in users:
        assert body["userId"] == key and body["eventType"] == "NewUserAdded"
        assert set(body) == {"eventId", "eventType", "occurredAt", "userId", "role", "groupId"}

    logs = [(key, json.loads(value)) for key, value in read_topic("MonitoringLogsGathered")
            if key in expected_counts]
    assert len(logs) == len(expected_counts)
    for key, body in logs:
        assert body["attemptId"] == key == body["logId"]
        assert body["eventType"] == "MonitoringLogsGathered" and body["status"] == "Ready"
        assert body["eventCount"] == expected_counts[key]
    print("Kafka registration and monitoring outboxes passed", flush=True)


if __name__ == "__main__":
    accounts = check_identity()
    counts = check_monitoring(*accounts)
    check_kafka(accounts, counts)
