using Miri.Core;
using Miri.Pet;

namespace Miri.App;

internal sealed partial class Visitor
{
    private const double PreviewTimeoutSeconds = 8;
    private const double AskTimeoutSeconds = 20;
    private const double HelpRetrySeconds = 3600;
    private const int MaxWorkSpots = 6;

    private CancellationTokenSource? _decorCts;
    private TaskCompletionSource<HouseMessage>? _previewTcs;
    private bool _askingDecor;
    private double _nextHelpAt;

    private bool DecorBusy => _decorCts != null;

    private int _question;   // a late answer to an older one doesn't count

    private void OnPreviewed(HouseMessage message)
    {
        if (message.Id != _question.ToString()) return;
        if (message.Type == HouseProtocol.Cancel)   // the user moved something themselves
        {
            CancelDecor(sendCancel: false);
            if (_sceneKind is SceneKind.Work or SceneKind.Small) EndScene(done: false);
        }
        else _previewTcs?.TrySetResult(message);
    }

    private void CancelDecor(bool sendCancel = true)
    {
        bool hadPending = _previewTcs != null || _askingDecor;
        _previewTcs?.TrySetCanceled();
        _previewTcs = null;
        if (_askingDecor)
        {
            _shell.CancelAsk();
            if (_pet is { IsDragging: false } him) him.Play(PetAnimation.Sit, 0.1);   // the bow is over
        }
        if (_decorCts is { } cts)
        {
            _decorCts = null;
            cts.Cancel();
            cts.Dispose();
        }
        if (sendCancel && hadPending && _house.Connected)
            _house.Send(new HouseMessage(HouseProtocol.Cancel));
    }

    private async Task<HouseMessage?> RequestPreviewAsync(HouseArrange what, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<HouseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _previewTcs = tcs;
        _house.Send(new HouseMessage(HouseProtocol.Arrange, Id: (++_question).ToString(), Arrange: what));
        try
        {
            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(PreviewTimeoutSeconds), ct);
        }
        catch (TimeoutException)
        {
            if (_house.Connected) _house.Send(new HouseMessage(HouseProtocol.Cancel));
            return null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            if (ReferenceEquals(_previewTcs, tcs)) _previewTcs = null;
        }
    }

    private bool OnGuestCommand(string said)
    {
        if (_extras.Visitor is not { Decor: { } decor } who) return false;
        if (DuoCommands.Read(decor, said) is not { } cmd) return false;
        _wishTimer?.Stop();   // the end of an older wish must not touch this one

        if (_shell.IsBusy)
        {
            SayDecor(decor, "not-now");
            return true;
        }
        if (cmd.Do == "calm")
        {
            _mischief?.Rest(TimeSpan.FromHours(1));
            SayDecor(decor, "calm");
            return true;
        }
        if (cmd.Do == "play")
        {
            _mischief?.Rest(TimeSpan.Zero);
            SayDecor(decor, "play");
            return true;
        }
        if (OnWish(who, decor, cmd.Do ?? cmd.What?.Do ?? "", cmd.What?.Kind)) return true;
        if (cmd.Line != null)
        {
            SayDecor(decor, cmd.Line);
            return true;
        }
        if (cmd.What is { Look.Theme: "tet" } && SeasonCalendar.Tet(HouseClock.Now) == null)
        {
            SayDecor(decor, "not-season");
            return true;
        }
        if (cmd.What != null)
        {
            if (!_house.Connected || _pet == null)
            {
                SayDecor(decor, "not-now");
                return true;
            }
            _ = RunArrangeAsync(who, decor, cmd.What, questionOverride: null, silentIfNone: false);
            return true;
        }
        return false;
    }

    private void SayDecor(ExtrasDecor decor, string key)
    {
        if (_shell.IsBusy || _pet is not { } him || !decor.Lines.TryGetValue(key, out var line)) return;
        _shell.Say(_shell.In(line), him);
    }

    private async Task RunArrangeAsync(ExtrasVisitor who, ExtrasDecor decor, HouseArrange what, ExtrasText? questionOverride, bool silentIfNone)
    {
        CancellationTokenSource? cts = null;
        try
        {
            EndScene(done: false);
            CancelDecor();
            cts = _decorCts = new CancellationTokenSource();
            var preview = await RequestPreviewAsync(what, cts.Token);
            if (!ReferenceEquals(_decorCts, cts) || cts.IsCancellationRequested || _pet is not { } him) return;
            if (preview == null)
            {
                if (!silentIfNone) SayDecor(decor, "not-now");
                return;
            }

            switch (preview.Text)
            {
                case "locked":
                    if (!silentIfNone) SayDecor(decor, "locked");
                    return;
                case "same":
                    if (!silentIfNone) SayDecor(decor, "same");
                    return;
                case "none":
                    if (!silentIfNone) SayDecor(decor, what.Do == "undo" ? "nothing" : "none");
                    return;
                case not "ok":
                    return;
            }

            // a chat began while the house was thinking
            if (_shell.IsBusy || questionOverride != null && _shell.BubbleOpen)
            {
                _house.Send(new HouseMessage(HouseProtocol.Cancel));
                return;
            }

            var question = questionOverride ?? decor.Lines.GetValueOrDefault(what.Do == "undo" ? "ask-undo" : "ask");
            if (question == null)
            {
                if (_house.Connected) _house.Send(new HouseMessage(HouseProtocol.Cancel));
                return;
            }

            ApplyPose(who, him, her: false, "bow", AskTimeoutSeconds, left: false);
            _askingDecor = true;
            bool yes;
            try
            {
                yes = await _shell.Ask(_shell.In(question), him, _shell.In(decor.Yes), _shell.In(decor.No), TimeSpan.FromSeconds(AskTimeoutSeconds));
            }
            finally
            {
                _askingDecor = false;
                if (!cts.IsCancellationRequested && _pet == him && !him.IsDragging) him.Play(PetAnimation.Sit, 0.1);   // the bow is over (CancelDecor ends it itself)
            }

            if (!ReferenceEquals(_decorCts, cts) || cts.IsCancellationRequested || _pet == null || !_house.Connected) return;
            ClearDecorCts(cts);
            if (!yes)
            {
                _house.Send(new HouseMessage(HouseProtocol.Cancel));
                SayDecor(decor, "no");
                return;
            }

            bool isDecor = what.Do is "tidy" or "look" or "surprise" or "move" or "undo";
            var beats = BuildWorkBeats(who, decor, him, preview.Spots ?? [], isDecor);
            StartScene(beats, SceneKind.Work, onEnd: done =>
            {
                if (!done)
                {
                    if (!_workApplied && _house.Connected) _house.Send(new HouseMessage(HouseProtocol.Apply));
                    return;
                }
                if (isDecor && !PaceOff && Random.Shared.Next(3) == 0 && _pet != null && _house.Connected)
                    _ = RunTiltGagAsync(who, decor);
            });
        }
        catch (Exception ex) { AppShell.Log("VisitorDecor: " + ex); }
        finally
        {
            if (cts != null) ClearDecorCts(cts);
        }
    }

    private void ClearDecorCts(CancellationTokenSource cts)
    {
        if (!ReferenceEquals(_decorCts, cts)) return;
        _decorCts = null;
        cts.Dispose();
    }

    private List<ExtrasBeat> BuildWorkBeats(ExtrasVisitor who, ExtrasDecor decor, PetController him, List<HouseSpot> spots, bool isDecor)
    {
        var work = ScreenMetrics.WorkAreaDip();
        double leftPx = ScreenMetrics.ToPx(work.Left);
        double floorPx = ScreenMetrics.ToPx(work.Bottom);
        double hisX = ScreenMetrics.ToPx(him.Position.X);

        var beats = new List<ExtrasBeat>();
        foreach (var spot in spots.OrderBy(s => Math.Abs(s.X - hisX)).Take(MaxWorkSpots))
        {
            double atX = spot.X - him.SizePx >= leftPx ? spot.X - him.SizePx : spot.X + him.SizePx;
            bool left = atX >= spot.X;
            string pose = floorPx - spot.Feet > 10 ? "ReachUp" : "Nudge";
            beats.Add(new ExtrasBeat("him", At: atX, Pose: pose, Seconds: 1.1, Left: left, Apply: spot.Id, Wait: 1.1));
        }

        beats.Add(new ExtrasBeat("him", Apply: "", Wait: 1.2));
        if (isDecor)
        {
            if (decor.Lines.TryGetValue("done", out var doneLine))
                beats.Add(new ExtrasBeat("him", Say: doneLine, Wait: 5));
            if (!PaceOff && who.Duo?.Lines.TryGetValue("decorated", out var herLine) == true)
                beats.Add(new ExtrasBeat("her", Say: herLine, Wait: 4));
        }
        return beats;
    }

    private async Task RunTiltGagAsync(ExtrasVisitor who, ExtrasDecor decor)
    {
        CancellationTokenSource? cts = null;
        try
        {
            _shell.EndSaying();
            if (DecorBusy || Playing || _pet == null || !_house.Connected || !_house.CanCome || _her.CurrentAnimation is PetAnimation.Sleep or PetAnimation.Eat) return;
            cts = _decorCts = new CancellationTokenSource();
            var tiltPreview = await RequestPreviewAsync(new HouseArrange("tilt"), cts.Token);
            if (!ReferenceEquals(_decorCts, cts) || cts.IsCancellationRequested || tiltPreview is not { Text: "ok", Spots: [var pic, ..] })
                return;
            ClearDecorCts(cts);

            bool tilted = await PlayAndWaitAsync(
                [new ExtrasBeat("her", At: pic.X, Pose: "ReachUp", Seconds: 1.1, Apply: "", Wait: 1.5)]);
            if (!tilted || DecorBusy || _pet == null || !_house.Connected) return;

            cts = _decorCts = new CancellationTokenSource();
            var straightPreview = await RequestPreviewAsync(new HouseArrange("straighten"), cts.Token);
            if (!ReferenceEquals(_decorCts, cts) || cts.IsCancellationRequested || straightPreview is not { Text: "ok", Spots: [var pic2, ..] })
                return;
            ClearDecorCts(cts);

            var beats = new List<ExtrasBeat>();
            if (decor.Lines.TryGetValue("tilted", out var line))
                beats.Add(new ExtrasBeat("him", Say: line, Wait: 2.5));
            bool room = pic2.X + 2.2 * _her.SizePx <= ScreenMetrics.ToPx(ScreenMetrics.WorkAreaDip().Right);
            beats.Add(new ExtrasBeat("her", At: pic2.X + (room ? 1.2 : -1.2) * _her.SizePx, Pose: "Smug", Seconds: 4, Left: room));   // out of the way
            beats.Add(new ExtrasBeat("him", At: pic2.X, Pose: "ReachUp", Seconds: 1.1, Apply: "", Wait: 1.1));
            StartScene(beats, SceneKind.Work, onEnd: StraightAgain);
        }
        catch (Exception ex) { AppShell.Log("VisitorDecor tilt: " + ex); }
        finally
        {
            if (cts != null) ClearDecorCts(cts);
        }
    }

    private Task<bool> PlayAndWaitAsync(List<ExtrasBeat> beats)
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        StartScene(beats, SceneKind.Work, onEnd: done =>
        {
            StraightAgain(done);
            tcs.TrySetResult(done);
        });
        return tcs.Task;
    }

    /// <summary>A joke that ends early leaves no crooked picture: the house straightens it on a cancel.</summary>
    private void StraightAgain(bool done)
    {
        if (!done && _house.Connected) _house.Send(new HouseMessage(HouseProtocol.Cancel));
    }

    // ------------------------------------------------------------------ daily small help

    private void TickSmallHelp()
    {
        if (!_settings.SmallHelp || _pet == null || !_extras.Welcomed || Playing || DecorBusy || Now < _nextHelpAt) return;
        var today = ExtrasRules.Day(HouseClock.Now);
        if (_extras.LastHelp == today || PetController.IdleMilliseconds() >= 60_000 || !BothFree()) return;
        _ = RunSmallHelpAsync(today);
    }

    private async Task RunSmallHelpAsync(DateOnly today)
    {
        var cts = _decorCts = new CancellationTokenSource();
        try
        {
            string[] kinds = ["water", "lamp-on", "fruit"];
            Random.Shared.Shuffle(kinds);
            foreach (string kind in kinds)
            {
                var preview = await RequestPreviewAsync(new HouseArrange(kind), cts.Token);
                if (!ReferenceEquals(_decorCts, cts) || cts.IsCancellationRequested || _pet is not { } him) return;
                if (preview is not { Text: "ok", Spots: [var spot, ..] }) continue;
                if (!BothFree())
                {
                    if (_house.Connected) _house.Send(new HouseMessage(HouseProtocol.Cancel));
                    break;
                }
                ClearDecorCts(cts);

                var work = ScreenMetrics.WorkAreaDip();
                double leftPx = ScreenMetrics.ToPx(work.Left);
                double floorPx = ScreenMetrics.ToPx(work.Bottom);
                double atX = spot.X - him.SizePx >= leftPx ? spot.X - him.SizePx : spot.X + him.SizePx;
                bool left = atX >= spot.X;
                string pose = floorPx - spot.Feet > 10 ? "ReachUp" : "Nudge";
                StartScene(
                    [new ExtrasBeat("him", At: atX, Pose: pose, Seconds: 1.1, Left: left, Apply: "", Wait: 1.1)],
                    SceneKind.Small,
                    onEnd: done =>
                    {
                        if (done) _extras.LastHelp = today;
                        else
                        {
                            if (!_workApplied && _house.Connected) _house.Send(new HouseMessage(HouseProtocol.Cancel));
                            _nextHelpAt = Now + HelpRetrySeconds;
                        }
                    });
                return;
            }
            _nextHelpAt = Now + HelpRetrySeconds;
        }
        catch (Exception ex)
        {
            AppShell.Log("VisitorDecor help: " + ex);
            _nextHelpAt = Now + HelpRetrySeconds;
        }
        finally
        {
            ClearDecorCts(cts);
        }
    }
}
