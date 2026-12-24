using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace KeyMacro
{
    /// <summary>Runs every enabled macro at the same time, each on its own thread, until stopped.</summary>
    public sealed class MacroRunner
    {
        readonly IKeySink sink;
        readonly CancellationTokenSource cancel = new CancellationTokenSource();
        readonly List<Thread> threads = new List<Thread>();
        int running;
        string error;

        /// <summary>Raised once, on a worker thread, when every macro has ended. Null means no problem.</summary>
        public event Action<string> Finished;

        public MacroRunner(IKeySink sink) { this.sink = sink; }

        public void Start(IEnumerable<Macro> macros)
        {
            var list = macros.ToList();
            running = list.Count;
            Native.timeBeginPeriod(1);
            foreach (var macro in list)
            {
                var t = new Thread(() => Run(macro)) { IsBackground = true };
                threads.Add(t);
            }
            threads.ForEach(t => t.Start());
        }

        public void Stop() => cancel.Cancel();

        /// <summary>Stops and waits for held keys to be released.</summary>
        public void StopAndWait()
        {
            Stop();
            threads.ForEach(t => t.Join(1000));
        }

        void Run(Macro m)
        {
            try
            {
                if (m.Mode == MacroMode.Hold) Hold(Parse(m.Keys), m.HoldRepeatMs);
                else Repeat(m);
            }
            catch (OperationCanceledException) { }
            catch (TargetException e)
            {
                Interlocked.CompareExchange(ref error, e.Message, null);
                cancel.Cancel();
            }
            if (Interlocked.Decrement(ref running) > 0) return;
            Native.timeEndPeriod(1);
            Finished?.Invoke(error);
        }

        void Repeat(Macro m)
        {
            var random = new Random(Guid.NewGuid().GetHashCode());
            // A spam macro is a one-step sequence. The press itself counts towards the interval.
            var press = Math.Min(30, m.EveryMs / 2);
            var steps = m.Mode == MacroMode.Spam
                ? new List<Step> { new Step { Keys = m.Keys, HoldMs = press, WaitMs = m.EveryMs - press } }
                : m.Steps;
            var parsed = steps.Select(s => (Chord: Parse(s.Keys), s.HoldMs, s.WaitMs)).ToList();
            for (var i = 0; m.Times == 0 || i < m.Times; i++)
                foreach (var s in parsed)
                {
                    WaitReady();
                    try { sink.Down(s.Chord, false); Wait(s.HoldMs); }
                    finally { Release(s.Chord); }
                    // Never spin flat out, even when every delay is 0.
                    Wait(Math.Max(1, s.WaitMs + (m.RandomMs > 0 ? random.Next(m.RandomMs + 1) : 0)));
                }
        }

        void Hold(Chord chord, int repeatMs)
        {
            while (true)
            {
                WaitReady();
                try
                {
                    sink.Down(chord, false);
                    var sinceRepeat = 0;
                    while (sink.Ready)
                    {
                        // Look up at least every 25 ms so the key is let go soon after the app loses focus.
                        var slice = repeatMs == 0 ? 25 : Math.Min(25, repeatMs - sinceRepeat);
                        Wait(slice);
                        sinceRepeat += slice;
                        if (repeatMs == 0 || sinceRepeat < repeatMs) continue;
                        sinceRepeat = 0;
                        sink.Down(chord, true);
                    }
                }
                finally { Release(chord); }
            }
        }

        // Runs in finally blocks, where a closed app must not hide the original reason for stopping.
        void Release(Chord chord)
        {
            try { sink.Up(chord); }
            catch (TargetException e) { Interlocked.CompareExchange(ref error, e.Message, null); cancel.Cancel(); }
        }

        void WaitReady()
        {
            cancel.Token.ThrowIfCancellationRequested();
            while (!sink.Ready) Wait(25);
        }

        void Wait(int ms)
        {
            if (cancel.Token.WaitHandle.WaitOne(ms)) throw new OperationCanceledException();
        }

        static Chord Parse(string s) => Chord.TryParse(s, out var c) ? c : throw new ArgumentException("Bad key: " + s);
    }
}
