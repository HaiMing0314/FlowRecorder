$ErrorActionPreference = 'Stop'
$source = [IO.File]::ReadAllText("$PSScriptRoot\..\src\TaskData.cs")
$probe = @"
namespace FlowRecorder {
    using System;
    public static class PlaybackTests {
        public static void Run() {
            var plain = new TaskDefinition { StartMs = 0, IntervalMs = 1500 };
            for (int i=0; i<13; i++) plain.Steps.Add(new Step { X = i+10, Y = 25, WaitMs = i == 2 ? (int?)2920 : null });
            long time = 0;
            int count = 0;
            var direct = new Playback(plain, c => { throw new Exception("Unexpected screen check"); });
            direct.Confirm(time,true);
            Func<Step,bool?> send = s => {
                if (s != plain.Steps[count++]) throw new Exception("Out of order or repeated step");
                return true;
            };
            for (int i=0; i<13; i++) {
                if (direct.Due != time + (i == 0 ? 0 : i == 2 ? 2920 : 1500)) throw new Exception("Wrong next delay");
                time = direct.Due;
                direct.Tick(() => time,true,send);
                if (count != i+1) throw new Exception("Missing action");
            }
            if (direct.Phase != PlaybackPhase.Finished) throw new Exception("Position-only playback stalled");

            plain.Steps[1].Check = new ScreenCheck { Enabled = true, X = 30, Y = 30, TimeoutMs = 100 };
            var deliberate = new Playback(plain, c => new CheckOutcome { Sampled = true, Passed = false });
            count = 0;
            deliberate.Confirm(time,true);
            deliberate.Tick(() => time,true,send);
            time = deliberate.Due;
            deliberate.Tick(() => time,true,send);
            if (deliberate.Phase != PlaybackPhase.VerifyingStep || deliberate.Position != 1 || count != 2)
                throw new Exception("Manual result check lost");
            time = deliberate.Deadline;
            deliberate.Tick(() => time,true,send);
            if (deliberate.Phase != PlaybackPhase.AwaitingStep || deliberate.Position != 1 || count != 2)
                throw new Exception("Manual result check repeated input without confirmation");

            var task = new TaskDefinition { StartMs = 0, IntervalMs = 0 };
            var first = new Step {
                PreCheck = new ScreenCheck { Enabled = true, X = 30, Y = 30, TimeoutMs = 100 },
                Alternative = new ScreenCheck { Enabled = true, X = 60, Y = 60 },
                SkipIfAbsent = true
            };
            task.Steps.Add(first);
            task.Steps.Add(new Step { Confirm = true });
            int clicks = 0;
            long now = 0;
            bool sampled = true;
            int hit = 60;
            Func<Step,bool?> act = s => { clicks++; return true; };
            Func<long> clock = () => now;
            Func<Playback> create = () => {
                var play = new Playback(task, c => new CheckOutcome { Sampled = sampled, Passed = sampled && c.X == hit });
                play.Confirm(now, true);
                play.Tick(clock, true, act);
                return play;
            };
            var p = create();
            p.Tick(clock, true, act);
            p.Tick(clock, true, act);
            if (p.Position != 1 || clicks != 1) throw new Exception("Alternative failed");
            first.Confirm = true;
            p = create();
            p.Tick(clock, true, act);
            p.Tick(clock, true, act);
            if (p.Phase != PlaybackPhase.AwaitingStep) throw new Exception("Missing confirmation");
            p.Confirm(now,true);
            hit = -1;
            p.Tick(clock,true,act);
            now += 100;
            p.Tick(clock,true,act);
            p.Tick(clock,true,act);
            if (p.Position != 1 || clicks != 1 || p.Phase != PlaybackPhase.AwaitingStep)
                throw new Exception("Confirmation leaked after optional step");
            sampled = false;
            p = create();
            now += 100;
            p.Tick(clock,true,act);
            if (p.Position != 0 || p.Attempt != 2 || clicks != 1) throw new Exception("Unreadable screen skipped");
            sampled = true;
            first.SkipIfAbsent = false;
            p = create();
            now += 100;
            p.Tick(clock,true,act);
            if (p.Attempt != 2 || p.Phase != PlaybackPhase.AwaitingStep) throw new Exception("Required step skipped");
            first.SkipIfAbsent = true;
            task.LoopStart = task.LoopEnd = 1;
            task.LoopRuns = 2;
            p = create();
            now += 100;
            p.Tick(clock,true,act);
            if (p.Position != 0 || p.LoopRun != 2 || clicks != 1) throw new Exception("Loop lost");
            task.LoopRuns = 1;
            first.Confirm = false;
            first.SkipIfAbsent = false;
            first.AlternativeTarget = 2;
            first.NextTarget = 3;
            task.Steps[1].Confirm = false;
            task.Steps[1].Key = "Enter";
            task.Steps.Add(new Step { Key = "Space", NextTarget = 0 });
            hit = 60;
            p = create();
            p.Tick(clock,true,act);
            if (p.Position != 1 || clicks != 1) throw new Exception("Alternate branch clicked primary");
            p.Tick(clock,true,act);
            if (p.Position != 2 || clicks != 2) throw new Exception("Alternate action failed");
            hit = 30;
            p = create();
            p.Tick(clock,true,act);
            p.Tick(clock,true,act);
            if (p.Position != 2 || clicks != 3) throw new Exception("Primary branch failed");
            p.Tick(clock,true,act);
            if (p.Phase != PlaybackPhase.Finished) throw new Exception("End branch failed");
            p = new Playback(task, c => CheckOutcome.Pass());
            p.StartAt(1);
            p.Confirm(now,true);
            p.Tick(clock,true,act);
            if (p.Position != 2 || clicks != 5) throw new Exception("Start position ignored");
            first.NextTarget = 1;
            try { task.Validate(); throw new Exception("Backward jump accepted"); }
            catch (System.IO.InvalidDataException) {}
            var settings = new PanelSettings();
            settings.InitializePrograms(false);
            if (settings.Programs.Count != 0) throw new Exception("Unexpected default");
            settings.InitializePrograms(true);
            var game = settings.Programs[0];
            if (game.LaunchPath != game.Executable) throw new Exception("Legacy launch");
            game.Launcher = @"C:\Program Files\PGLauncher\PGLauncher.exe";
            settings.InitializePrograms(true);
            if (game.Launcher != null) throw new Exception("Legacy implicit launcher retained");
            game.Launcher = @"C:\Program Files\PGLauncher\PGLauncher.exe";
            game.ExplicitLauncher = true;
            settings.InitializePrograms(true);
            if (game.LaunchPath != game.Launcher) throw new Exception("Custom launch lost");
            var other = settings.FindOrAddProgram(@"C:\Other\Test.exe");
            if (other.LaunchPath != other.Executable || other.ToString() != "Test") throw new Exception("Profile failed");
        }
    }
}
"@
Add-Type -TypeDefinition ($source + [Environment]::NewLine + $probe) -ReferencedAssemblies System.dll,System.Core.dll,System.Web.Extensions.dll
[FlowRecorder.PlaybackTests]::Run()
'Playback tests passed.'
