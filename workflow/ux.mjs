import { createRequire } from "node:module";
import { mkdir, writeFile } from "node:fs/promises";
import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { fileURLToPath } from "node:url";
import {
  command,
  fakeGroup,
  history,
  origin,
  publish,
  register,
  results,
  runtime,
  save,
  schedule,
  start,
  submit,
  testSpec,
  until,
} from "../implementation/checks/platform-api.mjs";

if (!["localhost", "127.0.0.1"].includes(new URL(origin).hostname))
  throw new Error("Только локальный стенд");
const { firefox } = createRequire(import.meta.url)(
  process.env.PLAYWRIGHT_PATH || "playwright",
);
const version = process.argv[2] || "after";
if (!["before", "after"].includes(version)) throw new Error("before / after");
const baseline = version === "before";
const output = fileURLToPath(new URL("./screenshots/", import.meta.url));
await mkdir(output, { recursive: true });

async function scenario(width, height) {
  const touch = width < 1000;
  const group = fakeGroup();
  const suffix = randomUUID().slice(0, 8);
  const password = randomUUID();
  const student = await register("Student", "student", group, {
    login: "anna_" + suffix,
    password,
    firstName: "Анна",
    lastName: "Акимова",
    middleName: "Дмитриевна",
  });
  const second = await register("Student", "second" + suffix, group, {
    firstName: "Павел",
    lastName: "Ларионов",
    middleName: "Николаевич",
  });
  await register("Student", "third" + suffix, group, {
    firstName: "Татьяна",
    lastName: "Кудрявцева",
    middleName: "Константиновна",
  });
  const { token } = await register("Teacher", "teacher", undefined, {
    login: "elena_" + suffix,
    password,
    firstName: "Елена",
    lastName: "Орлова",
    middleName: "Андреевна",
  });
  const spec = testSpec("FreeNavigation", "алгоритмы", { manual: true });
  spec.name = "Алгоритмы и структуры данных";
  spec.questions[0].content =
    "Бинарный поиск можно применять к отсортированному массиву. Верно ли это?";
  spec.questions[1].content =
    "Какова сложность бинарного поиска? Поясните свой ответ.";
  const { testId } = await publish(token, spec);
  const { sessionId } = await schedule(
    token,
    testId,
    group,
    "Бинарный поиск · Самостоятельная работа",
  );
  await schedule(
    token,
    testId,
    group,
    "Практическое занятие № 5 · Поиск подстрок в текстах и сравнение эффективности алгоритмов",
  );
  await command(token, sessionId, "start");
  await until(
    "открытие",
    async () => (await runtime(student.token, sessionId)).canStart,
  );
  const first = await start(second.token, sessionId);
  await save(
    second.token,
    first.attemptId,
    spec.questions[0].questionId,
    spec.questions[0].choices[1].id,
  );
  await submit(second.token, first.attemptId);
  await until(
    "пересдача",
    async () => (await runtime(second.token, sessionId)).canStart,
  );
  const repeat = await start(second.token, sessionId);
  await save(
    second.token,
    repeat.attemptId,
    spec.questions[0].questionId,
    spec.questions[0].choices[0].id,
  );
  await save(
    second.token,
    repeat.attemptId,
    spec.questions[1].questionId,
    "O(log n), если есть быстрый доступ к середине интервала.",
  );
  await submit(second.token, repeat.attemptId);
  const actions = {};
  const frames = {};
  const errors = [];
  let section = "";
  const open = async (login) => {
    const page = await browser.newPage({
      viewport: { width, height },
      hasTouch: touch,
      locale: "ru-RU",
      timezoneId: "Europe/Moscow",
    });
    page.setDefaultTimeout(13000);
    page.on("pageerror", (err) => errors.push(err.message));
    page.on("dialog", (dialog) => {
      if (!dialog.message().startsWith("Зачесть попытку"))
        actions[section]?.push("Подтверждение");
      void dialog.accept();
    });
    await page.goto(origin + "/login");
    await page.locator("[name=login]").fill(login + "_" + suffix);
    await page.locator("[name=password]").fill(password);
    await page.getByRole("button", { name: "Войти", exact: true }).click();
    await page
      .getByText("Бинарный поиск · Самостоятельная работа", { exact: true })
      .first()
      .waitFor();
    return page;
  };
  const teacher = await open("elena");
  const studentPage = await open("anna");
  const shot = async (page, label) => {
    await page.evaluate(() => document.fonts.ready);
    await page.waitForTimeout(300);
    frames[label] = await page.evaluate(() => ({
      width: innerWidth,
      height: innerHeight,
      overflow: Math.max(0, document.documentElement.scrollWidth - innerWidth),
    }));
    await page.screenshot({
      path: output + version + "-" + width + "-" + label + ".png",
    });
    console.log(width, label, frames[label]);
  };
  const step = (title) => {
    section = title;
    actions[title] = [];
  };
  const act = async (locator, label) => {
    if (touch) await locator.tap();
    else await locator.click();
    actions[section].push(label);
  };
  const button = (page, name) =>
    page.getByRole("button", { name, exact: typeof name === "string" });
  const link = (page, name) =>
    page.getByRole("link", { name, exact: typeof name === "string" });
  try {
    await shot(teacher, "sessions");
    await shot(studentPage, "assignments");
    if (!baseline) {
      const code = studentPage.getByLabel("Код преподавателя из 6 цифр");
      const search = studentPage.getByLabel("Найти сессию");
      await code.fill("1234");
      await search.fill("несуществующая");
      await studentPage
        .getByText("Сессии не найдены.", { exact: false })
        .first()
        .waitFor();
      const request = studentPage.waitForResponse((r) =>
        r.url().endsWith("/api/sessions/sessions"),
      );
      await studentPage.evaluate(() =>
        window.dispatchEvent(new Event("online")),
      );
      await request;
      assert.equal(await code.inputValue(), "1234");
      assert.equal(await search.inputValue(), "несуществующая");
      await search.fill("");
      await code.fill("");
    }
    step("Пройти и сдать");
    await act(link(studentPage, "Начать"), "Начать");
    await act(button(studentPage, "Начать тест"), "Начать тест");
    await act(studentPage.getByText("Неверно", { exact: true }), "Неверно");
    await act(button(studentPage, "Сохранить ответ"), "Сохранить");
    await studentPage.getByText("Ответ сохранён", { exact: true }).waitFor();
    await act(studentPage.getByText("Верно", { exact: true }), "Верно");
    await shot(studentPage, "answer");
    await act(button(studentPage, "Далее"), "Далее");
    const text = studentPage.getByRole("textbox", { name: /Ваш ответ/ });
    await act(text, "Поле ответа");
    await text.fill(
      "O(log n). На каждом шаге область поиска уменьшается вдвое.",
    );
    await text.press("Control+a");
    await text.press("Control+c");
    await text.dispatchEvent("contextmenu", { bubbles: true });
    await studentPage.waitForTimeout(1200);
    await act(button(studentPage, "Сдать работу"), "Сдать работу");
    await act(
      button(studentPage.getByRole("dialog"), "Сдать работу"),
      "Подтвердить сдачу",
    );
    await until(
      "история",
      async () =>
        (await history(student.token)).find((s) => s.sessionId === sessionId)
          ?.attempts.length === 1,
    );
    await studentPage
      .getByText(/На проверке|на проверке|проверки преподавател/)
      .first()
      .waitFor();
    await shot(studentPage, "submitted");
    step("Открыть ответы после сдачи");
    await act(link(studentPage, /Ответы и результат/), "Ответы и результат");
    await studentPage.getByText("Ваш ответ", { exact: true }).waitFor();
    await shot(studentPage, "review");
    step("Вернуться к истории");
    await act(
      link(studentPage, "К списку результатов"),
      "К списку результатов",
    );
    await link(studentPage, /Открыть ответы/)
      .first()
      .waitFor();
    await shot(studentPage, "history");
    step("Открыть ведомость");
    await act(
      teacher
        .getByRole("listitem")
        .filter({ hasText: "Бинарный поиск" })
        .getByRole("link", { name: "Ведомость" }),
      "Ведомость",
    );
    await teacher
      .getByText(/Акимова/)
      .first()
      .waitFor();
    await shot(teacher, "sheet");
    step("Поставить баллы первой работе и открыть следующую");
    await act(button(teacher, /Проверить работы/), "Проверить работы");
    const field = teacher.getByRole("spinbutton").last();
    await act(field, "Поле баллов");
    await field.fill("1");
    await shot(teacher, "grading");
    const before = teacher.url();
    if (baseline) {
      await act(button(teacher, "Сохранить баллы"), "Сохранить баллы");
      await act(button(teacher, "Следующая работа"), "Следующая работа");
    } else
      await act(button(teacher, "Сохранить и дальше"), "Сохранить и дальше");
    await teacher.waitForURL((url) => url.href !== before);
    await field.waitFor();
    await until("оценка", async () =>
      (await results(token, sessionId)).participants.some((p) =>
        p.attempts.some((a) => a.status === "Graded"),
      ),
    );
    if (!baseline) {
      assert.equal(actions[section].length, 3);
      await teacher.getByRole("heading", { name: /Ларионов/ }).waitFor();
      await field.fill("1");
      await teacher.route("**/grades", (route) => route.abort(), { times: 1 });
      await button(teacher, "Сохранить баллы").click();
      await teacher.getByText(/Введённые баллы/).waitFor();
      assert.equal(await field.inputValue(), "1");
      await button(teacher, "Сохранить баллы").click();
      await teacher.getByText("Баллы сохранены", { exact: true }).waitFor();
      await until("вторая работа", async () =>
        (await results(token, sessionId)).participants.some(
          (p) => p.studentId === second.user.userId && p.grade?.score === 2,
        ),
      );
    }
    step("Вернуться к ведомости");
    await act(
      button(teacher, "Вернуться к ведомости"),
      "Вернуться к ведомости",
    );
    await teacher
      .getByText(/Акимова/)
      .first()
      .waitFor();
    step("Перейти из ведомости в журнал и открыть попытку");
    if (touch) {
      const selector = teacher.getByLabel("Раздел сессии");
      await selector.selectOption({ label: "Журнал" });
      actions[section].push("Открыть список", "Журнал");
    } else await act(link(teacher, "Журнал"), "Журнал");
    await teacher.getByRole("heading", { name: "Журнал действий" }).waitFor();
    if (baseline)
      await teacher
        .getByText(/Акимова/)
        .first()
        .waitFor();
    else
      await link(teacher, /Открыть попытку.*Акимова/)
        .first()
        .waitFor();
    await shot(teacher, "journal");
    if (baseline) {
      await act(
        teacher.locator("summary").filter({ hasText: "Акимова" }).first(),
        "Детали сигнала",
      );
      await act(link(teacher, "Открыть попытку").first(), "Открыть попытку");
    } else
      await act(
        link(teacher, /Открыть попытку.*Акимова/).first(),
        "Открыть попытку",
      );
    await teacher
      .getByText(/Длительность/)
      .first()
      .waitFor();
    await shot(teacher, "log");
    if (!baseline) {
      for (const label of [
        "Начало попытки",
        "Ответ сохранён",
        "Ответ изменён",
        "Переход к вопросу",
        "Работа сдана",
        "Вызов контекстного меню",
      ]) {
        await teacher
          .locator("ol")
          .getByText(label, { exact: true })
          .first()
          .waitFor();
      }
      await link(teacher, "Все участники").click();
      await teacher
        .locator("summary")
        .filter({ hasText: "Все студенты" })
        .click();
      await teacher.getByRole("checkbox", { name: /Акимова/ }).check();
      await teacher.getByRole("checkbox", { name: /Ларионов/ }).check();
      await teacher
        .getByText(/Выбрано · 2/)
        .first()
        .waitFor();
      await teacher.getByLabel("Группа", { exact: true }).selectOption(group);
      await teacher
        .getByText(/Выбрано · 2/)
        .first()
        .click();
      await teacher.getByText("Все события", { exact: true }).first().click();
      await button(teacher, /Ответ изменён/).click();
      await teacher.getByText("Событий · 1", { exact: true }).waitFor();
      await studentPage
        .getByText("В зачёте", { exact: true })
        .first()
        .waitFor();
      await shot(studentPage, "graded");
      await teacher.setViewportSize({ width: height, height: width });
      await shot(teacher, "rotation");
      await teacher.goto(origin + "/sessions/" + sessionId + "/results");
      await teacher
        .getByText(/Ларионов/)
        .first()
        .waitFor();
      const filter = teacher.getByRole("searchbox", { name: "Найти студента" });
      await filter.fill("Ларионов");
      await teacher.getByText("Студентов · 1 из 3").waitFor();
      await button(teacher, /Попытки · 2/).click();
      await button(teacher, "Выбрать для итога").click();
      await teacher
        .getByText(/В зачёте попытка №1/)
        .first()
        .waitFor();
      await until("выбор", async () =>
        (await results(token, sessionId)).participants.some(
          (p) =>
            p.studentId === second.user.userId &&
            p.overridden &&
            p.selectedAttemptId === first.attemptId,
        ),
      );
      assert.ok(Object.values(frames).every((f) => !f.overflow));
      assert.deepEqual(errors, []);
    }
  } catch (e) {
    for (const page of [teacher, studentPage])
      console.error(
        page.url(),
        (await page.locator("body").innerText()).slice(0, 1500),
      );
    console.error(errors);
    throw e;
  } finally {
    await teacher.close();
    await studentPage.close();
  }
  await writeFile(
    output + version + "-" + width + ".json",
    JSON.stringify(
      {
        browser: "Firefox " + browser.version(),
        touch,
        actions,
        frames,
        errors,
      },
      null,
      2,
    ) + "\n",
  );
}
const browser = await firefox.launch();
try {
  await Promise.all(
    [
      [1440, 900],
      [390, 844],
    ].map(([w, h]) => scenario(w, h)),
  );
} finally {
  await browser.close();
}
