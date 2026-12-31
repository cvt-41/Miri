using Miri.Core;
using Miri.Pet;

namespace Miri.App;

// What you can ask for besides furniture.
internal sealed partial class Visitor
{
    /// <param name="kind">The furniture for "go".</param>
    /// <returns>False: not one of these.</returns>
    private bool OnWish(ExtrasVisitor who, ExtrasDecor decor, string wish, string? kind)
    {
        if (_pet is not { } him || wish is not ("eat" or "sit" or "sleep" or "wake" or "tea" or "come" or "go" or "scene")) return false;
        EndScene(done: false);
        CancelDecor();
        var line = decor.Lines.GetValueOrDefault(wish);
        switch (wish)
        {
            case "eat":
                if (him.Feed()) Afterwards(() => SayDecor(decor, "eat"));
                else SayDecor(decor, "full");
                break;
            case "sit":
                ApplyPose(who, him, her: false, "Sit", 120, left: false);
                SayDecor(decor, wish);
                break;
            case "sleep":
                SayDecor(decor, wish);
                him.Nap();
                Afterwards(() => { if (him.HoldStill && !_shell.Typing && !_shell.IsBusy) _shell.CloseBubble(); });   // sleeps once it's closed
                break;
            case "wake":
                him.StayUp();
                if (him.CurrentAnimation == PetAnimation.Sleep) him.EndVisit();   // out of bed
                him.Play(PetAnimation.Happy, 2);
                SayDecor(decor, wish);
                break;
            case "tea":
                Perform(new ExtrasBeat("him", Pose: "tea", Seconds: 8, Say: line, Wait: 8));
                break;
            case "come":
                Perform(new ExtrasBeat("him", At: ScreenMetrics.ToPx(ScreenMetrics.CursorDip().X) - him.SizePx / 2.0, Pose: "smile", Seconds: 4, Say: line, Wait: 4));
                break;
            case "go":
                if (_spots?.Find(s => s.Kind == kind && s.Visible) is not { } spot) SayDecor(decor, _spots?.Exists(s => s.Kind == kind) == true ? "not-now" : "none");   // there, but covered
                else Perform(new ExtrasBeat("him", Go: "there", Side: spot.Prop == _house.Prop ? 1.3 : null, Say: line, Wait: 3), spot);   // beside it when it's taken
                break;
            case "scene":
                if (who.Duo is { } duo && !_her.Paused && !_her.IsDragging && DesktopVisible && _director.Pick(duo.Plays, Ready) is { } play)
                {
                    _shell.CloseBubble();   // an open one would end the scene
                    StartPlay(play, lines: true, kind: SceneKind.Small);   // asked for: also when they don't play on their own
                }
                else SayDecor(decor, "not-now");
                break;
        }
        return true;
    }

    private void Afterwards(Action what)
    {
        _wishTimer = After(5, what);
        _wishTimer.Start();
    }

    private void Perform(ExtrasBeat beat, HouseSpot? spot = null)
    {
        _shell.CloseBubble();
        StartScene([beat], SceneKind.Small, spot);
    }
}
