using Microsoft.Extensions.Caching.Memory;
using StackExchange.Redis;
using System.Diagnostics;
using System.Text.Json;

// Isolated warm-read comparison, no real keys or student records.
const int Students = 2000, Questions = 32, Readers = 32, Reads = 64000;
using var connection = await ConnectionMultiplexer.ConnectAsync("tyma-lab-redis:6379");
using var memory = new MemoryCache(new MemoryCacheOptions { SizeLimit = 32 * 1024 * 1024 });
var redis = connection.GetDatabase();
var keys = Enumerable.Range(0, Students).Select(n => $"sample:{n / 200}:{n}").ToArray();
var payloads = keys.Select(_ => new byte[Questions * 32]).ToArray();
for (int i = 0; i < Students; i++) {
    Random.Shared.NextBytes(payloads[i]);
    memory.Set(keys[i], payloads[i], new MemoryCacheEntryOptions().SetSize(512 + 72 * Questions)
        .SetSlidingExpiration(TimeSpan.FromMinutes(10)));
    await redis.StringSetAsync(keys[i], payloads[i], TimeSpan.FromMinutes(10));
}
for (int round = 0; round < 4; round++)
foreach (bool remote in new[] { round % 2 == 0, round % 2 != 0 }) {
    var latencies = new double[Reads];
    var start = Stopwatch.GetTimestamp();
    await Task.WhenAll(Enumerable.Range(0, Readers).Select(worker => Task.Run(async () => {
        for (int i = worker; i < Reads; i += Readers) {
            int id = i % Students;
            var stamp = Stopwatch.GetTimestamp();
            byte[]? value = remote ? (byte[]?)await redis.StringGetAsync(keys[id]) : memory.Get<byte[]>(keys[id]);
            latencies[i] = Stopwatch.GetElapsedTime(stamp).TotalMicroseconds;
            if (value is null || !value.AsSpan().SequenceEqual(payloads[id])) throw new InvalidDataException();
        }
    })));
    double seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
    Array.Sort(latencies);
    Console.WriteLine(JsonSerializer.Serialize(new {
        round, warmup = round == 0, cache = remote ? "Redis" : "MemoryCache", reads = Reads,
        readers = Readers, bytes = Questions * 32, ops = Math.Round(Reads / seconds), seconds,
        p50us = latencies[Reads / 2 - 1], p95us = latencies[Reads * 95 / 100 - 1], p99us = latencies[Reads * 99 / 100 - 1]
    }));
}
