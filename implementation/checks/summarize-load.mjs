// node checks/summarize-load.mjs docs/load-results [--cores 8 --memory-mib 12000] [--details]
// node checks/summarize-load.mjs --sql run.jsonl | psql ... -XqAt | sha256sum
import { existsSync, readFileSync, readdirSync, statSync } from 'node:fs';
import { basename, join } from 'node:path';
import { parseArgs } from 'node:util';
import { passed, rates } from './controlled-metrics.mjs';
import { ladder } from './controlled-questions.mjs';

const { values, positionals } = parseArgs({ allowPositionals: true, options: {
  cores: { type: 'string' }, 'memory-mib': { type: 'string' }, details: { type: 'boolean' }, sql: { type: 'boolean' }
} });
for (const option of ['cores', 'memory-mib']) {
  if (values[option] != null && !(Number(values[option]) > 0)) throw new Error('Invalid --' + option);
}
if (!positionals.length) throw new Error('Provide one or more run.jsonl files or a results directory');

const files = [...new Set(positionals.flatMap(path => statSync(path).isDirectory()
  ? readdirSync(path).sort().map(entry => join(path, entry)) : path))]
  .filter(path => path.endsWith('.jsonl') && !path.endsWith('.resources.jsonl'));

function read(file) {
  return readFileSync(file, 'utf8').split(/\r?\n/).flatMap((line, i) => {
    if (!line.trim()) return [];
    try { return [JSON.parse(line)]; }
    catch { throw new Error(file + ' line ' + (i + 1) + ' is not valid JSON'); }
  });
}

if (values.sql) {
  if (files.length !== 1) throw new Error('Use --sql with a single load run');
  const ids = [...new Set(read(files[0]).filter(row => ['prepared', 'setup'].includes(row.type))
    .map(row => row.sessionId).filter(Boolean))];
  if (!ids.length || ids.some(id => !/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(id))) {
    throw new Error('Missing or invalid session UUID');
  }
  console.log(`COPY (
  SELECT a.attempt_id, kv.key, kv.value
  FROM (
    SELECT session_id, attempt_id, answers FROM test_taking.attempts
    UNION ALL SELECT session_id, attempt_id, answers FROM test_taking.attempt_history
  ) AS a CROSS JOIN LATERAL jsonb_each_text(a.answers) kv
  WHERE a.session_id IN (${ids.map(id => "'" + id + "'").join(', ')})
  ORDER BY a.attempt_id, kv.key::uuid
) TO STDOUT;`);
  process.exit(0);
}

const sum = (rows, get = n => n) => rows.reduce((total, row) => total + get(row), 0);
const format = (n, digits = 2) => Number.isFinite(n) ? String(+n.toFixed(digits)).replace('.', ',') : '—';
const mean = rows => rows.length ? sum(rows) / rows.length : null;
const peak = rows => rows.length ? Math.max(...rows) : null;
const range = rows => rows.length ? format(mean(rows)) + ' / ' + format(peak(rows)) : '—';
const percentile = sample => sample ? [sample.p50Ms, sample.p95Ms, sample.p99Ms, sample.maxMs].map(n => format(n)).join(' / ') : '—';
const cell = value => String(value ?? '—').replaceAll('|', '\\|').replace(/\s+/g, ' ');
function table(title, header, rows) {
  if (!rows.length) return;
  const line = row => console.log('| ' + row.map(cell).join(' | ') + ' |');
  console.log('\n## ' + title + '\n');
  line(header);
  line(header.map(() => '---'));
  rows.forEach(line);
}

const runs = [];
const cache = [];
for (const file of files) {
  const name = basename(file, '.jsonl');
  const data = read(file);
  if (data[0]?.cache) {
    for (const row of data.filter(r => !r.warmup)) cache.push([name, row.cache, row.round, row.readers, row.bytes, row.reads,
      row.ops, ...[row.p50us, row.p95us, row.p99us].map(n => format(n))]);
    continue;
  }
  if (data[0]?.type !== 'start') continue;
  const fileResources = file.replace(/\.jsonl$/, '.resources.jsonl');
  const resources = existsSync(fileResources) ? read(fileResources) : [];
  const fatal = data.find(row => row.type === 'fatal');
  const finish = data.find(row => row.type === 'finish');
  const phases = data.filter(row => row.elapsedMs != null);
  const stages = phases.filter(row => row.type === 'stage');
  for (const row of stages) {
    const seconds = row.elapsedMs / 1000;
    row.start = row.startedAt ?? Date.parse(row.at) - row.elapsedMs;
    row.end = row.start + row.elapsedMs;
    row.label = name + ' · ' + row.stage;
    row.technicalErrorPct ??= 100 * (row.errors + row.missingSse) / Math.max(1, row.requests + row.expected);
    row.speeds = rates(row.requestsPerSecond, seconds);
    row.proof = finish?.byPhase?.find(p => p.type === 'stage' && p.stage === row.stage)
      ?? (stages.length === 1 ? finish : undefined);
    row.ok = passed(row) && row.proof?.lost === 0 && row.proof?.verified === (row.save?.count ?? 0)
      && !row.proof?.wrongPoints && !finish?.wrongGrades && !finish?.unverified && !finish?.unexpectedAnswers;
    if (fatal && row === stages.at(-1)) row.ok = false;
  }
  const elapsed = sum(stages, row => row.elapsedMs) / 1000;
  const count = sum(stages, row => row.requests);
  const saved = sum(stages, row => row.savedInWindow ?? row.save?.count ?? 0);
  const full = sum(phases, row => row.requests);
  const issues = [];
  if (fatal) issues.push('Прервано · ' + fatal.message.trim());
  if (!finish) issues.push('Нет финальной сверки');
  if (finish && finish.totalRequests !== full) issues.push('Расходится сумма HTTP-запросов');
  if (finish && finish.acknowledged != null && finish.acknowledged !== sum(phases, row => row.save?.count ?? 0))
    issues.push('Расходится число подтверждений');
  if (finish && finish.graded !== (finish.attempts ?? stages.at(-1)?.students)) issues.push('Не подтверждены все оценки');
  if (stages.length !== (data[0].to ?? 1) - (data[0].from ?? 1) + 1) issues.push('Пройдено этапов ' + stages.length);
  for (const row of phases) {
    if (row.errors || row.missingSaves) issues.push([row.type, row.stage, 'ошибок', row.errors, 'без записи', row.missingSaves,
      ...Object.entries(row.failures).map(([key, n]) => key + ' × ' + n)].filter(v => v != null).join(' '));
  }
  runs.push({ name, stages, phases, finish, resources, issues, elapsed, count, saved, full });
}
if (!runs.length && !cache.length) throw new Error('No load or cache measurements found');

function resourcesFor(resources, stage) {
  const service = new Map();
  const hostCpu = [], hostCores = [], used = [], available = [];
  for (let i = 1; i < resources.length; i++) {
    const previous = resources[i - 1], current = resources[i];
    // Only whole sampling intervals, to keep setup and teardown CPU out of the measured phase.
    if (previous.ms < stage.start || current.ms > stage.end || current.ms <= previous.ms) continue;
    const cpu = current.cpu.map((value, j) => value - previous.cpu[j]);
    const busy = cpu[0] + cpu[1] + cpu[2] + cpu[5] + cpu[6];
    const cores = current.cores ?? Number(values.cores);
    const total = current.totalMiB ?? Number(values['memory-mib']);
    if (sum(cpu) > 0 && cpu.every(n => n >= 0)) {
      const ratio = busy / sum(cpu);
      hostCpu.push(100 * ratio);
      if (cores) hostCores.push(cores * ratio);
    }
    available.push(current.availableMiB);
    if (total) used.push(total - current.availableMiB);
    for (const [key, [pct, mib]] of Object.entries(current.services)) {
      if (!service.has(key)) service.set(key, { cpu: [], memory: [] });
      const samples = service.get(key);
      if (previous.services[key]) samples.cpu.push(pct / 100);
      samples.memory.push(mib);
    }
  }
  return { hostCpu, hostCores, used, available, service };
}

const stages = runs.flatMap(run => run.stages);
const serviceRows = [];
const hostRows = [];
const durations = [];
for (const run of runs) {
  const grouped = new Map();
  for (const stage of run.stages) {
    const { hostCpu, hostCores, available, used, service } = resourcesFor(run.resources, stage);
    hostRows.push([stage.label, hostCpu.length, range(hostCpu), range(hostCores), range(used),
      available.length ? Math.min(...available) : null, format(stage.generator.cpuCores), format(stage.generator.rssMiB)]);
    for (const [key, samples] of service) {
      const label = values.details ? stage.label : run.name;
      const id = label + '/' + key;
      if (!grouped.has(id)) grouped.set(id, { label, key, cpu: [], memory: [] });
      const target = grouped.get(id);
      target.cpu.push(...samples.cpu);
      target.memory.push(...samples.memory);
    }
  }
  for (const { label, key, cpu, memory } of [...grouped.values()].sort((a, b) => a.key.localeCompare(b.key))) {
    serviceRows.push([label, key, cpu.length, range(cpu), range(memory)]);
  }
  for (const row of run.phases) {
    const label = row.label ?? (run.name + ' · ' + row.type + (row.stage ? ' ' + row.stage : ''));
    for (const [op, sample] of Object.entries(row)) {
      if (sample?.p95Ms == null || (!values.details && row.type !== 'stage' && !['submit', 'card', 'join'].includes(op))) continue;
      durations.push([label, op, sample.count, percentile(sample), sample.over1s]);
    }
  }
}

table('Итог по прогонам', ['Прогон', 'Состояние', 'HTTP всего', 'HTTP на этапах', 'Секунды', 'RPS сред. / пик',
  'Записей/с', 'Подтверждено / сверено / потеряно', 'Не сверено', 'Оценок верно / неверно'],
runs.map(({ name, stages, issues, finish, elapsed, full, saved, count }) => [
  name, issues.length ? 'См. замечания' : stages.every(s => s.ok) ? 'В пределах целей' : 'Выход за цели',
  finish?.totalRequests ?? full, count, format(elapsed),
  format(count / elapsed) + ' / ' + format(peak(stages.map(r => r.speeds.maxRps).filter(Number.isFinite))),
  format(saved / elapsed), finish ? [finish.acknowledged ?? (finish.verified + finish.lost), finish.verified, finish.lost].join(' / ') : null,
  finish ? finish.unverified ?? 0 : null, finish ? finish.graded + ' / ' + finish.wrongGrades : null
]));
if (runs.length) console.log('\nHTTP всего и сверка включают подготовку, переходы и завершение. Скорости приведены только для измеряемых этапов. Пик относится к полной секунде, устойчивый диапазон — к скользящим окнам по 10 полных секунд.');
table('Нагрузка и пропускная способность', ['Прогон · этап', 'Сессии × места', 'Студенты / SSE', 'Секунды', 'HTTP', 'Сред. RPS',
  'Пик RPS', 'RPS за 10 с, мин. / макс.', 'Записей/с', 'Цели'],
stages.map(r => {
  const target = ladder[r.stage - 1];
  return [r.label, target.sessions + ' × ' + target.size, r.students + ' / ' + r.streams, format(r.elapsedMs / 1000),
    r.requests, format(r.speeds.avgRps), r.speeds.maxRps, format(r.speeds.min10sRps) + ' / ' + format(r.speeds.max10sRps),
    format(r.savesPerSecond), r.ok ? 'Да' : 'Нет'];
}));
table('Готовность вопроса и ответы, мс', ['Прогон · этап', 'Команд', 'SSE', 'Вопрос', 'Сохранение', 'Чтений ключа / всего пакета'],
  stages.map(r => [r.label, r.switches.length, percentile(r.sse), percentile(r.question), percentile(r.save), [r.key?.count ?? 0, r.fallback?.count ?? 0].join(' / ')]));
if (stages.length) console.log('\nЗадержки указаны как p50 / p95 / p99 / максимум. Готовность вопроса включает получение и декодирование данных до отрисовки. Операции привязаны к исходному переключению. Скорость записи учитывает момент фактического подтверждения.');
table('Ошибки и сверка по этапам', ['Прогон · этап', 'Ожидалось', 'Нет SSE / вопроса / записи', 'HTTP ≥400 или сеть',
  'Ошибки операций', 'Технические, %', 'Записано / сверено / потеряно'],
stages.map(r => [r.label, r.expected, [r.missingSse, r.missingQuestions, r.missingSaves].join(' / '),
  sum(Object.entries(r.responses), ([status, n]) => status === 'network' || +status >= 400 ? n : 0), r.errors, format(r.technicalErrorPct, 4),
  [r.save?.count ?? 0, r.proof?.verified ?? '—', r.proof?.lost ?? '—'].join(' / ')]));
if (stages.length) console.log('\nДоля технических ошибок учитывает ошибки операций и недоставленные SSE относительно числа HTTP-запросов и ожидаемых доставок. HTTP-ошибки приведены отдельно и не суммируются повторно.');
table('Замечания', ['Прогон', 'Наблюдение'], runs.flatMap(run => run.issues.map(issue => [run.name, issue])));
table('Хост и процесс генератора', ['Прогон · этап', 'Интервалов', 'CPU, %', 'CPU, ядер', 'Занято, МиБ', 'Доступно минимум, МиБ',
  'Node, ядер', 'Node RSS в конце, МиБ'], hostRows);
if (hostRows.length) console.log('\nПары для хоста и контейнеров означают среднее / пик по полным интервалам замеров внутри этапа. CPU хоста исключает idle, iowait и steal. Занято вычислено как MemTotal − MemAvailable. Для старых записей без числа ядер или объёма ОЗУ нужны --cores и --memory-mib. Node измерен самим процессом, второй раз к контейнеру generator его прибавлять не нужно.');
table('Контейнеры во время измеряемых этапов', [values.details ? 'Прогон · этап' : 'Прогон', 'Контейнер', 'Интервалов', 'CPU, ядер', 'Рабочая память, МиБ'], serviceRows);
table('Операции', ['Прогон · этап', 'Операция', 'Количество', 'p50 / p95 / p99 / макс., мс', 'Дольше 1 с'], durations);
table('Чтение из кеша после прогрева', ['Файл', 'Кеш', 'Раунд', 'Читателей', 'Байт', 'Чтений', 'Чтений/с', 'p50, мкс', 'p95, мкс', 'p99, мкс'], cache);
