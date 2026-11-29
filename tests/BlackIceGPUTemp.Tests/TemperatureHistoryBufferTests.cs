using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BlackIceGPUTemp.Monitoring.Abstractions;
using BlackIceGPUTemp.Monitoring.History;
using Xunit;

namespace BlackIceGPUTemp.Tests
{
    public sealed class FakeClock : IClock
    {
        private TimeSpan _elapsed;
        private readonly object _lock = new object();

        public TimeSpan Elapsed
        {
            get
            {
                lock (_lock)
                {
                    return _elapsed;
                }
            }
        }

        public void Advance(TimeSpan delta)
        {
            if (delta < TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(delta), "Cannot advance clock backwards.");
            }
            lock (_lock)
            {
                _elapsed += delta;
            }
        }

        public void Set(TimeSpan elapsed)
        {
            if (elapsed < TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(elapsed), "Elapsed time cannot be negative.");
            }
            lock (_lock)
            {
                _elapsed = elapsed;
            }
        }
    }

    public class TemperatureHistoryBufferTests
    {
        [Fact]
        public void Constructor_NullClock_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => new TemperatureHistoryBuffer(null!));
        }

        [Fact]
        public void Add_ValidReading_StoresTemperatureAndClockTime()
        {
            var clock = new FakeClock();
            var buffer = new TemperatureHistoryBuffer(clock);
            var reading = new TemperatureReading(65.5, "GPU Core", DateTimeOffset.UtcNow);

            clock.Advance(TimeSpan.FromMinutes(10));
            buffer.Add(reading);

            var snapshot = buffer.GetSnapshot();
            var sample = Assert.Single(snapshot);
            Assert.Equal(65.5, sample.TemperatureCelsius);
            Assert.Equal(TimeSpan.FromMinutes(10), sample.MonotonicTimestamp);
        }

        [Fact]
        public void Add_ReadingTimestampUtcDoesNotAffectSampleTime()
        {
            var clock = new FakeClock();
            var buffer = new TemperatureHistoryBuffer(clock);
            var pastUtc = DateTimeOffset.UtcNow.AddDays(-1);
            var reading = new TemperatureReading(70.0, "GPU Core", pastUtc);

            clock.Advance(TimeSpan.FromMinutes(5));
            buffer.Add(reading);

            var snapshot = buffer.GetSnapshot();
            var sample = Assert.Single(snapshot);
            Assert.Equal(TimeSpan.FromMinutes(5), sample.MonotonicTimestamp);
        }

        [Fact]
        public void AddGap_RecordsSampleWithNullTemperature()
        {
            var clock = new FakeClock();
            var buffer = new TemperatureHistoryBuffer(clock);

            clock.Advance(TimeSpan.FromMinutes(15));
            buffer.AddGap();

            var snapshot = buffer.GetSnapshot();
            var sample = Assert.Single(snapshot);
            Assert.Null(sample.TemperatureCelsius);
            Assert.Equal(TimeSpan.FromMinutes(15), sample.MonotonicTimestamp);
        }

        [Fact]
        public void AddGap_MultipleConsecutiveGaps_RecordedCorrectly()
        {
            var clock = new FakeClock();
            var buffer = new TemperatureHistoryBuffer(clock);

            clock.Advance(TimeSpan.FromMinutes(10));
            buffer.AddGap();
            clock.Advance(TimeSpan.FromMinutes(10));
            buffer.AddGap();
            clock.Advance(TimeSpan.FromMinutes(10));
            buffer.AddGap();

            var snapshot = buffer.GetSnapshot();
            Assert.Equal(3, snapshot.Count);
            Assert.All(snapshot, s => Assert.Null(s.TemperatureCelsius));
            Assert.Equal(TimeSpan.FromMinutes(10), snapshot[0].MonotonicTimestamp);
            Assert.Equal(TimeSpan.FromMinutes(20), snapshot[1].MonotonicTimestamp);
            Assert.Equal(TimeSpan.FromMinutes(30), snapshot[2].MonotonicTimestamp);
        }

        [Fact]
        public void Add_SamplesOlderThan100Minutes_AreRemoved()
        {
            var clock = new FakeClock();
            var buffer = new TemperatureHistoryBuffer(clock);

            clock.Advance(TimeSpan.FromMinutes(10));
            buffer.Add(new TemperatureReading(50.0, "GPU", DateTimeOffset.UtcNow));

            clock.Advance(TimeSpan.FromMinutes(95));
            buffer.Add(new TemperatureReading(55.0, "GPU", DateTimeOffset.UtcNow));

            clock.Advance(TimeSpan.FromMinutes(10));
            buffer.Add(new TemperatureReading(60.0, "GPU", DateTimeOffset.UtcNow));

            var snapshot = buffer.GetSnapshot();
            Assert.Equal(2, snapshot.Count);
            Assert.Equal(55.0, snapshot[0].TemperatureCelsius);
            Assert.Equal(60.0, snapshot[1].TemperatureCelsius);
        }

        [Fact]
        public void Add_SampleExactlyAt100MinuteBoundary_RemainsInBuffer()
        {
            var clock = new FakeClock();
            var buffer = new TemperatureHistoryBuffer(clock);

            clock.Advance(TimeSpan.FromMinutes(10));
            buffer.Add(new TemperatureReading(50.0, "GPU", DateTimeOffset.UtcNow));

            clock.Advance(TimeSpan.FromMinutes(90));
            buffer.Add(new TemperatureReading(55.0, "GPU", DateTimeOffset.UtcNow));

            clock.Advance(TimeSpan.FromMinutes(10));
            buffer.Add(new TemperatureReading(60.0, "GPU", DateTimeOffset.UtcNow));

            var snapshot = buffer.GetSnapshot();
            Assert.Equal(3, snapshot.Count);
            Assert.Equal(50.0, snapshot[0].TemperatureCelsius);
            Assert.Equal(55.0, snapshot[1].TemperatureCelsius);
            Assert.Equal(60.0, snapshot[2].TemperatureCelsius);
        }

        [Fact]
        public void GetSnapshot_RemovesExpiredSamplesEvenWithoutNewAdd()
        {
            var clock = new FakeClock();
            var buffer = new TemperatureHistoryBuffer(clock);

            clock.Advance(TimeSpan.FromMinutes(10));
            buffer.Add(new TemperatureReading(50.0, "GPU", DateTimeOffset.UtcNow));

            clock.Advance(TimeSpan.FromMinutes(95));
            buffer.Add(new TemperatureReading(55.0, "GPU", DateTimeOffset.UtcNow));

            clock.Advance(TimeSpan.FromMinutes(10));
            var snapshot = buffer.GetSnapshot();

            Assert.Single(snapshot);
            Assert.Equal(55.0, snapshot[0].TemperatureCelsius);
        }

        [Fact]
        public void GetSnapshot_AllSamplesExpired_RemovesAllSamples()
        {
            var clock = new FakeClock();
            var buffer = new TemperatureHistoryBuffer(clock);

            clock.Advance(TimeSpan.FromMinutes(10));
            buffer.Add(new TemperatureReading(50.0, "GPU", DateTimeOffset.UtcNow));

            clock.Advance(TimeSpan.FromMinutes(100).Add(TimeSpan.FromTicks(1)));
            var snapshot = buffer.GetSnapshot();

            Assert.Empty(snapshot);
        }

        [Fact]
        public void Add_AllSamplesExpired_RemovesOldSamplesBeforeKeepingNewSample()
        {
            var clock = new FakeClock();
            var buffer = new TemperatureHistoryBuffer(clock);

            clock.Advance(TimeSpan.FromMinutes(10));
            buffer.Add(new TemperatureReading(50.0, "GPU", DateTimeOffset.UtcNow));

            clock.Advance(TimeSpan.FromMinutes(100).Add(TimeSpan.FromTicks(1)));
            buffer.Add(new TemperatureReading(60.0, "GPU", DateTimeOffset.UtcNow));

            var snapshot = buffer.GetSnapshot();
            Assert.Single(snapshot);
            Assert.Equal(60.0, snapshot[0].TemperatureCelsius);
        }

        [Fact]
        public void GetSnapshot_ReturnsIndependentCopy()
        {
            var clock = new FakeClock();
            var buffer = new TemperatureHistoryBuffer(clock);

            clock.Advance(TimeSpan.FromMinutes(10));
            buffer.Add(new TemperatureReading(50.0, "GPU", DateTimeOffset.UtcNow));

            var snapshot1 = buffer.GetSnapshot();

            clock.Advance(TimeSpan.FromMinutes(10));
            buffer.Add(new TemperatureReading(55.0, "GPU", DateTimeOffset.UtcNow));

            var snapshot2 = buffer.GetSnapshot();

            Assert.Single(snapshot1);
            Assert.Equal(2, snapshot2.Count);
            Assert.Equal(50.0, snapshot1[0].TemperatureCelsius);
        }

        [Fact]
        public void GetSnapshot_CannotModifyInternalCollection()
        {
            var clock = new FakeClock();
            var buffer = new TemperatureHistoryBuffer(clock);

            clock.Advance(TimeSpan.FromMinutes(10));
            buffer.Add(new TemperatureReading(50.0, "GPU", DateTimeOffset.UtcNow));

            var snapshot = buffer.GetSnapshot();

            Assert.Throws<NotSupportedException>(() => ((IList<TemperatureHistorySample>)snapshot).Add(null!));
            Assert.Throws<NotSupportedException>(() => ((IList<TemperatureHistorySample>)snapshot).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<TemperatureHistorySample>)snapshot).RemoveAt(0));
        }

        [Fact]
        public void GetSnapshot_WithOutParameter_ReturnsCurrentClockTimeEvenAfterMinutesSinceLastSample()
        {
            var clock = new FakeClock();
            var buffer = new TemperatureHistoryBuffer(clock);

            clock.Advance(TimeSpan.FromMinutes(10));
            buffer.Add(new TemperatureReading(50.0, "GPU", DateTimeOffset.UtcNow));

            clock.Advance(TimeSpan.FromMinutes(5));
            var snapshot = buffer.GetSnapshot(out var currentTimestamp);

            Assert.Equal(TimeSpan.FromMinutes(15), currentTimestamp);
            Assert.Single(snapshot);
            Assert.Equal(50.0, snapshot[0].TemperatureCelsius);
            Assert.Equal(TimeSpan.FromMinutes(10), snapshot[0].MonotonicTimestamp);
        }

        [Fact]
        public void Add_NullReading_ThrowsArgumentNullException()
        {
            var clock = new FakeClock();
            var buffer = new TemperatureHistoryBuffer(clock);

            Assert.Throws<ArgumentNullException>(() => buffer.Add(null!));
        }

        [Fact]
        public async Task Concurrency_AddAndGetSnapshot_DoesNotCorruptCollection()
        {
            var clock = new FakeClock();
            var buffer = new TemperatureHistoryBuffer(clock);
            var errors = new List<Exception>();
            var errorLock = new object();
            const int iterations = 1000;
            const int threads = 10;

            var tasks = new Task[threads];
            for (int t = 0; t < threads; t++)
            {
                int threadId = t;
                tasks[t] = Task.Run(() =>
                {
                    try
                    {
                        var rnd = new Random(threadId);
                        for (int i = 0; i < iterations; i++)
                        {
                            clock.Advance(TimeSpan.FromMilliseconds(rnd.Next(1, 5)));

                            if (rnd.Next(3) == 0)
                            {
                                buffer.AddGap();
                            }
                            else
                            {
                                buffer.Add(new TemperatureReading(rnd.NextDouble() * 100, "GPU", DateTimeOffset.UtcNow));
                            }

                            if (rnd.Next(5) == 0)
                            {
                                var snapshot = buffer.GetSnapshot();
                                Assert.True(snapshot.Count >= 0);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        lock (errorLock)
                        {
                            errors.Add(ex);
                        }
                    }
                });
            }

            await Task.WhenAll(tasks);

            Assert.Empty(errors);

            var finalSnapshot = buffer.GetSnapshot();
            Assert.True(finalSnapshot.Count >= 0);
            Assert.True(finalSnapshot.Count <= iterations * threads);
        }
    }
}