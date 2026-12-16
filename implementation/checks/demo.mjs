import { randomUUID } from "node:crypto";
import { api, command, control, fakeGroup, origin, publish, register, runtime, schedule, testSpec, until } from "./platform-api.mjs";
import { blocks } from "./content.mjs";

if (!["localhost", "127.0.0.1"].includes(new URL(origin).hostname)) throw new Error("Запускайте демо только на локальном стенде.");
const suffix = randomUUID().slice(0, 8);
const group = fakeGroup();
const teacherLogin = "teacher_" + suffix;
const studentLogin = "student_" + suffix;
const password = randomUUID();
const [teacher, student] = await Promise.all([
  register("Teacher", "demo", undefined, {login: teacherLogin, password, firstName: "Елена", lastName: "Орлова", middleName: "Андреевна"}),
  register("Student", "demo", group, {login: studentLogin, password, firstName: "Алексей", lastName: "Смирнов", middleName: "Иванович"})
]);
const token = teacher.token;
const spec = testSpec("SharedAndControlled", "геометрия", { manual: true, questionSeconds: [null, 45] });
spec.name = "Прямоугольный треугольник";
const items = await blocks(token);
items[0].data.html = "<h2>Теорема Пифагора</h2><p>В прямоугольном треугольнике <strong>a</strong> и <strong>b</strong> — катеты, <strong>c</strong> — гипотенуза. Верно ли равенство?</p>";
items[3].data.code = "a, b = 3, 4\nc = (a ** 2 + b ** 2) ** 0.5\nprint(c)";
items[4].data.source = "graph LR; A[Катеты] --> B[Сумма квадратов] --> C[Квадрат гипотенузы]";
spec.questions[0].content = "Теорема Пифагора";
spec.questions[0].contentItems = items;
spec.questions[1].content = "Как изменится гипотенуза, если оба катета увеличить вдвое? Обоснуйте ответ.";
const { testId, draftTestId } = await publish(token, spec);
const title = "Геометрия · Практическое занятие";
const { sessionId } = await schedule(token, testId, group, title);
await command(token, sessionId, "start");
await until("roster", async () => {
  const view = await runtime(token, sessionId);
  return view.status === "Ready" && view.participants.some(person => person.studentId === student.user.userId);
});
const { run } = await control(token, sessionId, "runs");
const individual = testSpec("OnlyForward", "самопроверка", {manual: true});
individual.name = "Алгоритмы и структуры данных";
individual.questions[0].content = "Бинарный поиск можно применять к отсортированному массиву. Верно ли это?";
individual.questions[1].content = "Какова сложность бинарного поиска? Поясните свой ответ.";
const independent = await publish(token, individual);
const personal = await schedule(token, independent.testId, group, "Бинарный поиск · Самостоятельная работа");
await command(token, personal.sessionId, "start");
await until("independent assignment", async () => (await runtime(student.token, personal.sessionId)).canStart);
console.log(JSON.stringify({ teacherLogin, studentLogin, password, group, title, testId, draftTestId, sessionId,
  independentId: personal.sessionId, joinCode: run.joinCode }, null, 2));
