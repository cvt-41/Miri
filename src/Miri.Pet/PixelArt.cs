namespace Miri.Pet;

/// <summary>
/// Procedural 32x32 pixel art for Miri, built from ASCII maps.
/// Map chars: '.' / '_' / ' ' = leave as is, 'x' = erase (transparent),
/// 'w' fur, 's' shade, 'o' outline, 'e' eye, 'g' eye rim, 'h' sparkle, 'p' pupil, 'n' nose / inner ear.
/// </summary>
internal static class PixelArt
{
    public const int Size = 32;

    public static uint ColorOf(char c) => c switch
    {
        'w' => 0xFFF4F4F2, // fur
        's' => 0xFFC9CDD6, // shade
        'o' => 0xFF5A5E6B, // outline
        'e' => 0xFF7ED957, // eyes (bright green iris)
        'g' => 0xFF2F7A3B, // eye rim (deep green)
        'h' => 0xFFFFFFFF, // eye sparkle
        'p' => 0xFF1E1E1E, // pupil
        'n' => 0xFFE8A9A6, // nose / inner ear
        'r' => 0xFFFF6F91, // little hearts
        'y' => 0xFFFFD84A, // sparkle
        'b' => 0xFF4F8FD8, // food bowl
        'l' => 0xFF8FC1EE, // food bowl highlight
        'k' => 0xFFC8854A, // kibble
        'j' => 0xFF8A5530, // kibble (dark)
        't' => 0xFFFF8FA8, // tongue
        _ => 0x00000000,
    };

    // ------------------------------------------------------------------ components

    /// <summary>Front-facing head (closed chin), absolute rows 0..17.</summary>
    private static readonly string[] Head =
    {
        "................................", // 0
        "................................", // 1
        "................................", // 2
        "......o..............o..........", // 3
        "......oo............oo..........", // 4
        "......ono..........ono..........", // 5
        "......onno........onno..........", // 6
        "......onnnoooooooonnno..........", // 7
        ".....owwwwwwwwwwwwwwwso.........", // 8
        ".....owwwggwwwwwwggwwso.........", // 9  big round green eyes
        ".....owwghpgwwwwghpgwso.........", // 10
        ".....owwgeegwwwwgeegwso.........", // 11
        ".....owwwggwwwwwwggwwso.........", // 12
        "...ssownwwwwwnnwwwwwnsoss.......", // 13  nose, pink cheeks, whiskers
        ".....owwwwwowoowowwwwso.........", // 14
        "....sowwwwwwowwowwwwwsos........", // 15  cute "w" mouth
        "......owwwwwwwwwwwwwso..........", // 16
        ".......oooooooooooooo...........", // 17  chin
    };

    /// <summary>Sitting body, absolute rows 17..31 (opens the chin into the chest).</summary>
    private static readonly string[] SitBody =
    {
        ".......ooowwwwwwwwooo...........", // 17
        "........owwwwwwwwwso............", // 18
        "........owwwwwwwwwso............", // 19
        "........owwwwwwwwwso............", // 20
        ".......owwwwwwwwwwwso.....oo....", // 21
        ".......owwwwwwwwwwwso....owwo...", // 22
        "......owwwwwwwwwwwwwso...owwso..", // 23
        "......owwwwwwwwwwwwwso...owwso..", // 24
        ".....owwswwwwwwwwswwwso..owwso..", // 25
        ".....owwwswwwwwwswwwwso..owwso..", // 26
        ".....owwwswwwwwwswwwwso..owwso..", // 27
        ".....owwwswwowwwswwwwso..owwso..", // 28
        ".....owwwswwowwwswwwwsoooowwwso.", // 29
        ".....owwwswsowswswwwwswwwwwwso..", // 30
        "......ooooooooooooooooooooooo...", // 31
    };

    // Tail tip flicked to the right (x=24, y=20).
    private static readonly string[] TailFlick =
    {
        "....oo",  // 20
        "..xowwo", // 21
        "..owwso", // 22
    };
    private static readonly string[] EyesBlink =
    {
        "wwww____wwww",
        "wwww____wwww",
        "oooo____oooo",
        "wwww____wwww",
    };
    private static readonly string[] EyesNarrow =
    {
        "wwww____wwww",
        "oooo____oooo",
        "gepg____gepg",
        "wggw____wggw",
    };
    private static readonly string[] EyesHappy = // closed, content
    {
        "wwww____wwww",
        "woow____woow",
        "owwo____owwo",
        "wwww____wwww",
    };
    private static readonly string[] EyesLookRight =
    {
        "wggw____wggw",
        "ghpp____ghpp",
        "geep____geep",
        "wggw____wggw",
    };
    private static readonly string[] EyesSleep =
    {
        "wwww____wwww",
        "wwww____wwww",
        "woow____woow",
        "wwww____wwww",
    };
    private static readonly string[] EyesWide = // confused: one eye opens wider
    {
        "gggg____wggw",
        "ghpg____ghpg",
        "gppg____geeg",
        "gggg____wggw",
    };

    private static readonly string[] MouthOpen =
    {
        "woooow",
        "wonnow",
        "wwooww",
    };

    private static readonly string[] EarTwitchLeft = // x=4, y=3
    {
        "xxxxxx",
        "xoxxxx",
        "xonoox",
        "xonnno",
    };

    private static readonly string[] EyesHalf = // lids halfway down (between open and blink)
    {
        "wwww____wwww",
        "oooo____oooo",
        "ghpg____ghpg",
        "wggw____wggw",
    };
    private static readonly string[] EyesLookUp = // pupils rolled up: thinking
    {
        "wggw____wggw",
        "gpph____gpph",
        "geeg____geeg",
        "wggw____wggw",
    };
    private static readonly string[] EyesNone = Array.Empty<string>(); // keep the head's own eyes
    private static readonly string[] MouthSmall = { "woooow", "wwooww" }; // x=11, y=14: half-open

    private static readonly string[] Blush = { "n" };

    private static readonly string[] ThinkDots1 = { "oo", "oo" };
    private static readonly string[] ThinkDots2 = { "oo.oo", "oo.oo" };
    private static readonly string[] ThinkDots3 = { "oo.oo.oo", "oo.oo.oo" };

    private static readonly string[] Question =
    {
        ".oo.",
        "o..o",
        "...o",
        "..o.",
        "....",
        "..o.",
    };

    // Raised right paw (viewer's right), pointing up and out.
    private static readonly string[] PawRaised = // x=18, y=14
    {
        "......oo..",
        ".....owwo.",
        "....owwwo.",
        "...owwwso.",
        "..owwwso..",
        ".owwwso...",
        "owwwso....",
    };

    // ------------------------------------------------------------- walking (side)

    private static readonly string[] WalkBody =
    {
        "....oooooooo....................", // 15
        "...owwwwwwwwo...................", // 16
        "..owwwwwwwwwwo..................", // 17
        "..owwwwwwwwwwwo.................", // 18
        ".owwwwwwwwwwwwwo................", // 19
        ".owwwwwwwwwwwwwwwwwwwwso........", // 20
        ".owwwwwwwwwwwwwwwwwwwwso........", // 21
        ".owwwwwwwwwwwwwwwwwwwwso........", // 22
        ".owwwwwwwwwwwwwwwwwwwwso........", // 23
        ".oswwwwwwwwwwwwwwwwwwsso........", // 24
        "..osswwwwwwwwwwwwwwwssso........", // 25
        "...oooooooooooooooooooo.........", // 26
    };

    private static readonly string[] LegNear = { "owwso", "owwso", "owwso", "owwso", "owwso", "owwwo", ".ooo." }; // rows 25..31
    private static readonly string[] LegFar = { "ossso", "ossso", "ossso", "ossso", "ossso", "ossso", ".ooo." };

    private static readonly string[] WalkTail = // x=0, y=6
    {
        "...oo.",
        "..owwo",
        "..owso",
        ".owso.",
        "owso..",
        "owso..",
        "owso..",
        "owso..",
        "owso..",
        ".owso.",
        "..owso",
        "..owso",
    };
    private static readonly string[] WalkTailFlick =
    {
        "....oo",
        "...owo",
        "..owso",
        ".owso.",
        "owso..",
        "owso..",
        "owso..",
        "owso..",
        "owso..",
        ".owso.",
        "..owso",
        "..owso",
    };
    // ------------------------------------------------------------- sleeping (loaf)

    private static readonly string[] Loaf =
    {
        "..............oooooooooo........", // 18
        "............oowwwwwwwwwwoo......", // 19
        "...........owwwwwwwwwwwwwwo.....", // 20
        "..........owwwwwwwwwwwwwwwso....", // 21
        "..........owwwwwwwwwwwwwwwwso...", // 22
        "..........owwwwwwwwwwwwwwwwwso..", // 23
        "..........owwwwwwwwwwwwwwwwwso..", // 24
        "..........owwwwwwwwwwwwwwwwwso..", // 25
        "..........owwwwwwwwwwwwwwwwwso..", // 26
        "..........owwwwwwwwwwwwwwwwwso..", // 27
        "..........owwwwwwwwwwwwwwwwwso..", // 28
        "..........owwwwwwwwwwwwwwwwwso..", // 29
        "..........owwwwwwwwwwwwwwwwsso..", // 30
        "...........oooooooooooooooooo...", // 31
    };
    private static readonly string[] LoafBreath = // y=17, raises the back by one pixel
    {
        "...............oooooooo.........",
        "..............owwwwwwwwo........",
    };
    private static readonly string[] SleepTail = // y=27
    {
        "...........................o....",
        "..............ooooooooooooowo...",
        "............oowwwwwwwwwwwwwso...",
        "............osssssssssssssso....",
        "............ooooooooooooooo.....",
    };
    private static readonly string[] SleepPaws = // y=29
    {
        "....owwwwowwwwo.",
        "....owwwoowwwwo.",
        "....ooooooooooo.",
    };
    private static readonly string[] ZSmall =
    {
        "oooo",
        "..o.",
        ".o..",
        "oooo",
    };
    private static readonly string[] ZBig =
    {
        "ooooo",
        "...o.",
        "..o..",
        ".o...",
        "ooooo",
    };
    // ------------------------------------------------------- jumping / reaching (side)

    // Leg stretched down-left (hind legs in the air), shade on the right like LegNear.
    private static readonly string[] LegBackDown =
    {
        ".....owwso",
        "....owwso.",
        "...owwso..",
        "..owwso...",
        ".owwso....",
        "owwso.....",
        "owwwo.....",
        ".ooo......",
    };
    // Leg stretched down-right (front legs reaching for the landing).
    private static readonly string[] LegFrontDown =
    {
        "owwso.....",
        ".owwso....",
        "..owwso...",
        "...owwso..",
        "....owwso.",
        ".....owwso",
        ".....owwwo",
        "......ooo.",
    };
    private static readonly string[] PawTuck = { "owwso", "owwwo", ".ooo." }; // paw peeking under a crouched body

    // Front paw stretched high up-right; the paw pad ends at the top row of the stamp.
    private static readonly string[] ArmUp = // x=17
    {
        "........oooo..",
        ".......owwwwo.",
        ".......owwwso.",
        ".......owwwso.",
        "........owwso.",
        "........owwso.",
        "........owwso.",
        ".......owwso..",
        ".......owwso..",
        ".......owwso..",
        "......owwso...",
        "......owwso...",
        "......owwso...",
        ".....owwso....",
        ".....owwso....",
        "....owwso.....",
        "...owwso......",
        "..owwso.......",
        ".owwso........",
        "owwso.........",
    };
    // Front paw stretched down-right over a ledge; the paw pad ends at the bottom row.
    private static readonly string[] ArmDown =
    {
        "owwso......",
        ".owwso.....",
        "..owwso....",
        "...owwso...",
        "....owwwso.",
        "....owwwwso",
        ".....owwwso",
        "......oooo.",
    };

    // ------------------------------------------------------- purr / eat / smug

    private static readonly string[] HeartBig = { "rr.rr", "rrrrr", ".rrr.", "..r.." };
    private static readonly string[] HeartSmall = { "r.r", "rrr", ".r." };
    private static readonly string[] HeartTiny = { "r" };
    private static readonly string[] PurrLine = { ".o...", "o.o.o", "...o." };

    private static readonly string[] Bowl = // x=5, y=26: in front of her; row 31 is the ground line
    {
        ".oooooooooooooo.",
        "obllllllllllllbo",
        "obllbbbbbbbbbbbo",
        ".obbbbbbbbbbbbo.",
        "..obbbbbbbbbbo..",
        "...oooooooooo...",
    };

    private static readonly string[][] Kibble = // food left 0..4, x=6, y=24: the heap above the rim
    {
        Array.Empty<string>(),
        new[] { "", ".....jk.kj...." },
        new[] { "", "...kjkkjkkj..." },
        new[] { "......kjk.....", "..kjkkjkkjkk.." },
        new[] { "....kjkkjk....", "..kkjkkkjkkj.." },
    };

    private static readonly string[] EatBack = // x=11: her back, to the right of the lowered head
    {
        "..oooooo......",
        ".owwwwwwoo....",
        "owwwwwwwwwo...",
        "wwwwwwwwwwwo..",
        "wwwwwwwwwwwso.",
        "wwwwwwwwwwwso.",
        "wwwwwwwwwwwwss",   // from here on it meets the tail's own outline
        "wwwwwwwwwwwwss", "wwwwwwwwwwwwss", "wwwwwwwwwwwwss", "wwwwwwwwwwwwss", "wwwwwwwwwwwwss", "wwwwwwwwwwwwss", "wwwwwwwwwwwwss", "wwwwwwwwwwwwss",
    };

    private static readonly string[] EyesSmug = // heavy lids, glancing sideways
    {
        "wwww____wwww",
        "oooo____oooo",
        "gpeg____gpeg",
        "wggw____wggw",
    };
    private static readonly string[] MouthSmirk = // x=10, y=14: lopsided smile curling up on the right
    {
        "wwwoowwow",
        "wwwwwooww",
    };
    private static readonly string[] EarTiltRight = // x=18, y=3: right ear tipped outward
    {
        "xxxx...",
        "xxxx.o.",
        "xxooono",
        "onnnno.",
        "...no..",
    };
    private static readonly string[] TailTall = { ".oo..", "owwo.", "owwso", "owwso", "owwso", "owwso" }; // x=25, y=17
    private static readonly string[] TailTallFlick = { "...oo.", "ooowwo", "owwso.", "owwso.", "owwso.", "owwso." };
    private static readonly string[] SparkleSmall = { ".y.", "yhy", ".y." };
    private static readonly string[] SparkleBig = { "..y..", "..y..", "yyhyy", "..y..", "..y.." };

    // ------------------------------------------------------- play: sad / hug / nudge / tug

    private static readonly string[] EyesSad = // big wet puppy eyes looking up (x=8, y=9)
    {
        "gggg____gggg",
        "ghhg____ghhg",
        "gepg____gpeg",
        "wggw____wggw",
    };
    private static readonly string[] Tear = { "l", "l" };
    private static readonly string[] MouthFrown = { "wwooww", "wowwow" }; // x=11, y=14
    private static readonly string[] EarsFlat = // x=3, y=3: ears laid back like airplane wings
    {
        "xxxxxxxxxxxxxxxxxxxxxx",
        "xxxxxxxxxxxxxxxxxxxxxx",
        "xxxxxxxxxxxxxxxxxxxxxx",
        "oooo..............oooo",
        "onnnoooooooooooooonnno",
    };
    private static readonly string[] Pointer = // a tiny mouse pointer (the toy)
    {
        "p....",
        "pp...",
        "php..",
        "phhp.",
        "phhhp",
        "phpp.",
        "pp.p.",
    };
    private static readonly string[] PawBlob = { ".ooo.", "osswo", "ossso", ".ooo." };   // a shaded front paw, readable on her white chest
    private static readonly string[] EyesSqueeze = // >  < : squeezing with effort, still smiling
    {
        "owww____wwwo",
        "woow____woow",
        "owww____wwwo",
        "wwww____wwww",
    };
    private static readonly string[] PawGrip = { ".ooooooo", "owwwwsso", "osssssso", ".ooooooo" }; // a front paw stretched right, gripping
    private static readonly string[] SeekDot = { ".ooo.", "orrro", "orhro", "orrro", ".ooo." };   // a progress-bar dot (the toy), shiny
    private static readonly string[] Swish = { "o.", ".o", "o." };                                  // little motion marks

    // ------------------------------------------------------- after a tease: cheek pinch / sulk

    private static readonly string[] EyesAngry = // heavy lids slanting down to the middle: grumpy
    {
        "ooww____wwoo",
        "wooo____ooow",
        "wgpg____gpgw",
        "wggw____wggw",
    };
    // her right cheek pulled out sideways (x=21, y=12); f=1 stretches further
    private static readonly string[][] CheekStretch =
    {
        new[] { "wwso..", "wnwwso", "wwwso.", "wwso.." },
        new[] { "wwwwso", "wnnwwwso", "wwwwwso", "wwwso.." },
    };
    private static readonly string[] EyesHaughty = // eyes shut, nose in the air
    {
        "wwww____wwww",
        "oooo____oooo",
        "wwww____wwww",
        "wwww____wwww",
    };
    private static readonly string[] EyesPeek = // half-shut, peeking sideways: "are you coming?"
    {
        "wwww____wwww",
        "oooo____oooo",
        "wgpp____wgpp",
        "wwww____wwww",
    };
    private static readonly string[] MouthPout = { "wwwoowwww", "wwwwwwwww" }; // x=10, y=14: little pursed mouth
    private static readonly string[] AngerMark = { ".r.r.", "rr.rr", ".....", "rr.rr", ".r.r." };

    private static string[] Shade(string[] rows) => rows.Select(r => r.Replace('w', 's')).ToArray();
    private static string[] FlipV(string[] rows) => rows.Reverse().ToArray();

    // ------------------------------------------------------------------ frames

    public sealed record AnimDef(string Name, int[] DurationsMs, List<uint[]> Frames)
    {
        public double Fps => 1000.0 * Frames.Count / DurationsMs.Sum();
    }

    public static List<AnimDef> BuildAll()
    {
        var list = new List<AnimDef>
        {
            // Durations: one entry per frame; the frame count comes from the array length.
            Anim("Sit", new[] { 1200, 100, 100, 133, 1300, 67, 100, 67 }, SitIdleFrame),
            Anim("Walk", Enumerable.Repeat(67, 8).ToArray(), WalkFrame), // 2 ticks a frame at 32/s: a 500 ms cycle, so feet match ground speed
            Anim("Sleep", new[] { 750, 500, 500, 750, 500, 500 }, SleepFrame),
            Anim("Think", new[] { 300, 300, 300, 200, 400, 300 }, ThinkFrame),
            Anim("Talk", new[] { 100, 100, 100, 100, 100, 133 }, TalkFrame),
            Anim("Happy", new[] { 300, 200, 100, 100, 100, 600 }, HappyFrame),
            Anim("Confused", new[] { 133, 133, 300, 300, 167, 167 }, ConfusedFrame),
            Anim("Point", new[] { 200, 200, 200, 200 }, PointFrame),
            Anim("Crouch", new[] { 67, 67, 1000 }, CrouchFrame), // squashes down, then holds
            Anim("Jump", new[] { 67, 67, 67, 67 }, JumpFrame),
            Anim("Fall", new[] { 67, 67, 67, 67 }, FallFrame),
            Anim("ReachUp", new[] { 133, 133, 133, 133 }, ReachUpFrame),
            Anim("ReachDown", new[] { 133, 133, 133, 133 }, ReachDownFrame),
            Anim("Purr", Enumerable.Repeat(219, 6).ToArray(), PurrFrame),
            Anim("Eat", Meal.Select(s => s.Ms).ToArray(), EatFrame), // 4.5 s, the time it's played
            Anim("Smug", Enumerable.Repeat(250, 6).ToArray(), SmugFrame),
            Anim("Sad", new[] { 467, 219, 219, 219, 219, 567 }, SadFrame), // < 2 s, the time it's played
            Anim("Hug", new[] { 167, 167, 167, 167 }, f => HugFrame(f)),
            Anim("Nudge", new[] { 100, 100, 100, 100 }, NudgeFrame),
            Anim("Tug", new[] { 100, 100, 100, 100 }, f => TugFrame(f)),
            Anim("Climb", new[] { 167, 133, 133, 133, 133, 133, 133, 167 }, ClimbFrame), // < 1.25 s, the time it's played
            Anim("PullDot", new[] { 100, 100, 100, 100 }, f => TugFrame(f, SeekDot)),
            Anim("Pinch", new[] { 133, 133, 133, 133 }, PinchFrame),
            Anim("Sulk", new[] { 1200, 300, 600, 500, 300, 400 }, SulkFrame),
            Anim("LookAway", new[] { 150, 100, 150, 1600 }, LookAwayFrame), // 2 s, the time it's played
        };
        return list;
    }

    private static AnimDef Anim(string name, int[] durationsMs, Func<int, Canvas> frame) =>
        new(name, durationsMs, Enumerable.Range(0, durationsMs.Length).Select(f => frame(f).Pixels()).ToList());

    // Idle: tail double-flick, a long rest, then a soft blink (half-closed, closed, half-closed).
    private static Canvas SitIdleFrame(int f) => SitFrame(c =>
    {
        if (f is 1 or 3) c.Stamp(TailFlick, 24, 20);
        if (f is 5 or 7) c.Stamp(EyesHalf, 8, 9);
        if (f == 6) c.Stamp(EyesBlink, 8, 9);
    });

    // Dots appear one by one, an ear twitches, then she looks up while the dots fade.
    private static Canvas ThinkFrame(int f) => SitFrame(c =>
    {
        if (f == 0) c.Stamp(ThinkDots1, 23, 0);
        if (f == 1) c.Stamp(ThinkDots2, 23, 0);
        if (f is 2 or 3 or 4) c.Stamp(ThinkDots3, 23, 0);
        if (f == 3) c.Stamp(EarTwitchLeft, 4, 3);
        if (f >= 4) c.Stamp(EyesLookUp, 8, 9);
    });

    // Mouth shapes closed / small / open with a small head bob on the open vowels.
    private static Canvas TalkFrame(int f)
    {
        int[] mouth = { 0, 1, 2, 1, 0, 2 }; // 0 closed, 1 small, 2 open
        int bob = mouth[f] == 2 ? 1 : 0;
        var head = SideHead(EyesNone);
        if (mouth[f] == 1) head.Stamp(MouthSmall, 11, 14);
        if (mouth[f] == 2) head.Stamp(MouthOpen, 11, 14);
        return SitWithHead(head, bob);
    }

    // Eyes squint, close happily, then a little hop (whole body lifts) and a sparkle.
    private static Canvas HappyFrame(int f)
    {
        int[] hop = { 0, 0, 1, 2, 1, 0 };
        var sit = SitFrame(c =>
        {
            c.Stamp(f == 0 ? EyesNarrow : EyesHappy, 8, 9);
            c.Stamp(Blush, 8, 13); c.Stamp(Blush, 19, 13);
            if (f is 2 or 3) c.Stamp(TailFlick, 24, 20);
            if (f == 5) c.Stamp(SparkleSmall, 25, 3);
        });
        var c = new Canvas();
        c.StampCanvas(sit, 0, -hop[f]);
        return c;
    }

    // Sitting body with a separately drawn head shifted down by bob (chin reopened into the chest).
    private static Canvas SitWithHead(Canvas head, int bob)
    {
        var c = new Canvas();
        c.Stamp(SitBody, 0, 17);
        c.StampCanvas(head, 0, bob);
        c.Stamp(new[] { ".......ooowwwwwwwwooo" }, 0, 17 + bob);
        return c;
    }

    private static Canvas SitFrame(Action<Canvas>? patch = null)
    {
        var c = new Canvas();
        c.Stamp(Head, 0, 0);
        c.Stamp(SitBody, 0, 17);
        patch?.Invoke(c);
        return c;
    }

    private static Canvas WalkFrame(int f)
    {
        var c = new Canvas();
        // 8-frame trot: diagonal pairs (backNear+frontFar, backFar+frontNear) swing together.
        // Frames 0/4 = contact, 2/6 = passing (body up). The pair moving forward lifts 1 px.
        int[] bn = { 1, 2, 4, 6, 7, 6, 4, 2 };
        int[] ff = { 13, 14, 16, 17, 18, 17, 16, 14 };
        int[] bf = { 7, 6, 4, 2, 1, 2, 4, 6 };
        int[] fn = { 18, 17, 16, 14, 13, 14, 16, 17 };
        bool pairALifts = f is 1 or 2 or 3, pairBLifts = f is 5 or 6 or 7;
        int liftA = pairALifts ? (f == 2 ? -2 : -1) : 0, liftB = pairBLifts ? (f == 6 ? -2 : -1) : 0;
        int bob = (f % 4 is 2 or 3) ? -1 : 0;
        c.Stamp(LegFar, bf[f], 25 + liftB);
        c.Stamp(LegFar, ff[f], 25 + liftA);
        c.Stamp(LegNear, bn[f], 25 + liftA);
        c.Stamp(LegNear, fn[f], 25 + liftB);
        c.Stamp(f % 4 is 1 or 2 ? WalkTailFlick : WalkTail, 0, 6 + bob);
        c.Stamp(WalkBody, 0, 15 + bob);

        var head = new Canvas();
        head.Stamp(Head, 0, 0);
        head.Stamp(EyesLookRight, 8, 9);
        c.StampCanvas(head, 7, 5 + bob);
        return c;
    }

    // Slow breath: out, out, in, in (held), in, out, with the Zs drifting up and out.
    private static Canvas SleepFrame(int f)
    {
        bool breathIn = f is 2 or 3 or 4;
        var c = new Canvas();
        c.Stamp(Loaf, 0, 18);
        if (breathIn) c.Stamp(LoafBreath, 0, 17);
        c.Stamp(SleepTail, 0, 27);

        var head = new Canvas();
        head.Stamp(Head, 0, 0);
        head.Stamp(EyesSleep, 8, 9);
        c.StampCanvas(head, -3, 12);
        c.Stamp(SleepPaws, 0, 29);

        // small Z rises from her head; the big Z appears higher up and drifts away
        (int x, int y)[] zs = { (22, 10), (22, 9), (21, 11), (22, 9), (23, 8), (23, 7) };
        c.Stamp(ZSmall, zs[f].x, zs[f].y);
        if (f is 3 or 4) c.Stamp(ZBig, 25, 4);
        if (f == 5) c.Stamp(ZBig, 26, 2);
        return c;
    }

    private static Canvas ConfusedFrame(int f)
    {
        double[] tilt = { -0.08, -0.16, -0.2, -0.2, -0.16, -0.12 };
        int[] qy = { 3, 2, 2, 3, 3, 2 };
        var body = new Canvas();
        body.Stamp(SitBody, 0, 17);
        // fill the chest top so the sheared head never leaves a hole
        body.Stamp(new[] { "........owwwwwwwwwso" }, 0, 16);

        var head = new Canvas();
        head.Stamp(Head, 0, 0);
        head.Stamp(EyesWide, 8, 9);
        // open the chin into the chest (like the sitting pose)
        head.Stamp(new[] { "wwwwwwww" }, 10, 17);
        var tilted = head.ShearY(13.5, tilt[f]);
        body.StampCanvas(tilted, 0, 0);

        body.Stamp(Question, 25, qy[f]);
        return body;
    }

    private static Canvas PointFrame(int f)
    {
        int[] y = { 14, 13, 12, 13 };
        var c = SitFrame();
        c.Stamp(PawRaised, 18, y[f]);
        return c;
    }

    private static Canvas SideHead(string[] eyes)
    {
        var head = new Canvas();
        head.Stamp(Head, 0, 0);
        head.Stamp(eyes, 8, 9);
        return head;
    }

    // Squashed walk pose: body and head 3-4 px lower, paws splayed and tucked.
    // f: 0 half-way down, 1 down, 2 deepest (held).
    private static Canvas CrouchFrame(int f)
    {
        int d = f - 1; // -1, 0, +1 px relative to the original crouch
        var c = new Canvas();
        c.Stamp(Shade(PawTuck), 6, 29);
        c.Stamp(Shade(PawTuck), 14, 29);
        c.Stamp(PawTuck, 0, 29);
        c.Stamp(PawTuck, 19, 29);
        c.Stamp(WalkTail, 0, 8 + d);
        c.Stamp(WalkBody, 0, 17 + d);
        c.StampCanvas(SideHead(EyesLookRight), 7, 8 + d);
        return c;
    }

    // Going up: body tilted up to the right, hind legs pushing down-back, front paws reaching up, tail trailing.
    private static Canvas JumpFrame(int frame)
    {
        int f = new[] { 0, 1, 2, 1 }[frame]; // legs push, stretch, tuck back
        var c = new Canvas();
        c.Stamp(FlipV(frame % 2 == 0 ? WalkTail : WalkTailFlick), 0, 17);
        c.Stamp(Shade(LegBackDown), 8, 21 + f);
        c.Stamp(LegBackDown, 4, 22 + f);
        var body = new Canvas();
        body.Stamp(WalkBody, 3, 11);
        c.StampCanvas(body.ShearY(14, -0.35), 0, 0);
        c.Stamp(Shade(PawRaised), 22, 15 - f);
        c.StampCanvas(SideHead(EyesLookRight), 7, 0);
        c.Stamp(PawRaised, 20, 17 - f);
        return c;
    }

    // Going down: legs spread for landing, ears and tail blown up.
    private static Canvas FallFrame(int frame)
    {
        int f = new[] { 0, 1, 2, 1 }[frame]; // legs paddle down for the landing
        var c = new Canvas();
        c.Stamp(frame % 2 == 0 ? WalkTail : WalkTailFlick, 2, 2);
        c.Stamp(Shade(LegBackDown), 4, 21);
        c.Stamp(Shade(LegFrontDown), 12, 21);
        c.Stamp(LegBackDown, 0, 22 + f);
        c.Stamp(LegFrontDown, 16, 22 + f);
        c.Stamp(WalkBody, 2, 12);
        c.StampCanvas(SideHead(EyesLookRight), 7, 2);
        // ear tips stretched up by the air
        c.Stamp(new[] { "o..............o" }, 13, 4 - frame % 2);
        c.Stamp(new[] { "o..............o" }, 13, 3);
        return c;
    }

    // Sitting tall, neck stretched, near paw tapping high up-right.
    private static Canvas ReachUpFrame(int f)
    {
        var c = new Canvas();
        c.Stamp(SitBody, 0, 17);
        c.Stamp(new[] { "........owwwwwwwwwso", "........owwwwwwwwwso" }, 0, 15);
        c.StampCanvas(SideHead(EyesLookRight), 0, -2);
        c.Stamp(new[] { ".......ooowwwwwwwwooo" }, 0, 15);
        c.Stamp(ArmUp, 17, new[] { 2, 1, 0, 1 }[f]);
        return c;
    }

    // Standing on a ledge (row 31), leaning forward, near front paw pressing down at the bottom-right.
    private static readonly string[] EyesDownRight = // focused, looking down at what she presses
    {
        "wwww____wwww",
        "wggw____wggw",
        "ghep____ghep",
        "wgpp____wgpp",
    };
    // Her near front paw curled down to the right; the pad (bottom-right) is what touches the target.
    private static readonly string[] ArmTap =
    {
        "ooo.........",
        "wwwo........",
        "wwwwo.......",
        "owwwwo......",
        ".owwwso.....",
        "..owwwso....",
        "...owwwso...",
        "....owwwsoo.",
        ".....owwwwwo",
        ".....onwnwso",
        "......ooooo.",
    };

    // Sitting upright on the ledge, eyes on her paw, tapping down at the bottom-right (typing / pressing).
    private static Canvas ReachDownFrame(int f) => SitFrame(c =>
    {
        c.Stamp(Enumerable.Repeat("xxxxxxx", 11).ToArray(), 23, 20);   // tail tucked so the paw reads
        c.Stamp(EyesDownRight, 8, 9);
        c.Stamp(Blush, 8, 13); c.Stamp(Blush, 19, 13);
        c.Stamp(ArmTap, 18, new[] { 21, 20, 19, 20 }[f]);   // paw lifts between taps
    });

    // Being petted: eyes closed, blush, head bobbing, hearts floating up and shrinking.
    private static Canvas PurrFrame(int f)
    {
        var c = new Canvas();
        c.Stamp(SitBody, 0, 17);
        int bob = f % 2;
        var head = SideHead(EyesHappy);
        head.Stamp(Blush, 8, 13);
        head.Stamp(Blush, 19, 13);
        c.StampCanvas(head, 0, bob);
        c.Stamp(new[] { ".......ooowwwwwwwwooo" }, 0, 17 + bob); // reopen the chin into the chest
        c.Stamp(PurrLine, 0, bob == 0 ? 22 : 25);
        Heart(c, 23, f);
        Heart(c, 27, f + 3);
        return c;
    }

    // A heart floats up over 6 frames, shrinking as it rises.
    private static void Heart(Canvas c, int x, int phase)
    {
        switch (phase % 6)
        {
            case 0: c.Stamp(HeartBig, x, 10); break;
            case 1: c.Stamp(HeartBig, x, 9); break;
            case 2: c.Stamp(HeartBig, x, 7); break;
            case 3: c.Stamp(HeartSmall, x + 1, 6); break;
            case 4: c.Stamp(HeartSmall, x + 1, 4); break;
            default: c.Stamp(HeartTiny, x + 2, 3); break;
        }
    }

    // ---- eating: she looks at the bowl, dips her face in and munches, comes up to chew, goes back until it's empty, licks her lips

    private enum Bite { None, ChewLeft, ChewRight, Lick, LickSide }

    /// <param name="Dip">how far her head is lowered</param>
    /// <param name="Food">kibble left, 4..0</param>
    /// <param name="Crumb">a flying kibble (0,0 = none)</param>
    private readonly record struct EatStep(int Dip, int Food, int Ms, Bite Mouth = Bite.None, bool Tail = false, (int X, int Y) Crumb = default, bool EyesOpen = false);

    /// <summary>One whole meal, 4.5 s in total: the time <see cref="PetBehaviour.Feed"/> plays it.</summary>
    private static readonly EatStep[] Meal = BuildMeal();

    private static EatStep[] BuildMeal()
    {
        var m = new List<EatStep>
        {
            new(1, 4, 220, EyesOpen: true), new(2, 4, 60, EyesOpen: true), new(4, 4, 50), new(7, 4, 50), new(9, 4, 60),
        };
        Munch(4, 3, 0, 5); Munch(3, 3, 0, 2); Up(3); Chew(3, tail: true); Down(3);
        Munch(3, 2, 0, 5); Munch(2, 1, 2, 5); Up(1); Chew(1, tail: false); Down(1);
        Munch(1, 0, 0, 5); Up(0);
        m.Add(new(2, 0, 100, Bite.ChewLeft));
        m.Add(new(1, 0, 100, Bite.Lick));
        m.Add(new(1, 0, 100, Bite.LickSide, Tail: true));
        m.Add(new(1, 0, 100));
        m.Add(new(0, 0, 300, EyesOpen: true));
        return m.ToArray();

        // steps [from, to) of one mouthful; the food drops from `before` to `after` halfway
        void Munch(int before, int after, int from, int to)
        {
            var bite = new EatStep[]
            {
                new(10, before, 90), new(9, before, 80, Crumb: (4, 24)), new(10, before, 90, Crumb: (3, 26)),
                new(9, after, 80, Crumb: (23, 23)), new(10, after, 90, Crumb: (24, 25)),
            };
            m.AddRange(bite[from..to]);
        }
        void Up(int food) => m.AddRange(new EatStep[] { new(8, food, 50), new(5, food, 50), new(3, food, 60) });
        void Down(int food) => m.AddRange(new EatStep[] { new(2, food, 60), new(4, food, 50), new(7, food, 50), new(9, food, 60) });
        void Chew(int food, bool tail) => m.AddRange(new EatStep[]
        {
            new(2, food, 90, Bite.ChewLeft), new(1, food, 90, Bite.ChewRight, tail), new(2, food, 90, Bite.ChewLeft, tail), new(1, food, 90, Bite.ChewRight),
        });
    }

    private static Canvas EatFrame(int f)
    {
        var s = Meal[f];
        var c = new Canvas();
        c.Stamp(SitBody, 0, 17);
        if (s.Tail) c.Stamp(TailFlick, 24, 20);
        if (s.Dip >= 7)   // bent over the bowl: her back shows beside the head
        {
            c.Stamp(EatBack, 11, 27 - s.Dip);
            c.Stamp(new[] { "oooooooooooooo" }, 11, 31);
            c.Stamp(SitBody[4..].Select(r => r[24..]).ToArray(), 24, 21);   // the tail stays in front
        }

        var head = new Canvas();
        head.Stamp(Head, 0, 0);
        if (!s.EyesOpen)
        {
            head.Stamp(Enumerable.Repeat("wwwwwwwwwwwwwwww", 4).ToArray(), 6, 9);
            head.Stamp(EyesHappy, 8, 9);
        }
        if (s.Mouth is Bite.ChewLeft or Bite.ChewRight) head.Stamp(new[] { "wwwowwowwwww", "wwwwoowwwwww" }, 8, 14);   // mouth shut
        switch (s.Mouth)
        {
            case Bite.ChewLeft: head.Stamp(new[] { "ow", "ow", "ow", ".o" }, 4, 13); head.Stamp(Blush, 7, 14); break;   // cheek full
            case Bite.ChewRight: head.Stamp(new[] { "so", "so", "so", "o." }, 21, 13); head.Stamp(Blush, 19, 14); break;
            case Bite.Lick: head.Stamp(new[] { "oww", "ott", ".tt" }, 12, 14); break;
            case Bite.LickSide: head.Stamp(new[] { "ott", ".tt" }, 15, 14); break;
        }
        c.StampCanvas(head, 0, s.Dip);
        if (s.Dip < 3) c.Stamp(new[] { "wwwwwwww" }, 10, 17 + s.Dip);   // open the chin into the chest

        c.Stamp(Kibble[s.Food], 6, 24);
        c.Stamp(Bowl, 5, 26);
        if (s.Crumb != default) c.Stamp(new[] { "k" }, s.Crumb.X, s.Crumb.Y);
        return c;
    }

    // Teasing grin: heavy-lidded eyes, smirk, one ear tilted, tail up with a flick and a sparkle.
    // Sitting small: ears flat, big teary eyes, little frown; the tear rolls down.
    private static Canvas SadFrame(int f) => SitFrame(c =>
    {
        c.Stamp(EarsFlat, 3, 3);
        c.Stamp(EyesSad, 8, 9);
        c.Stamp(MouthFrown, 11, 14);
        if (f is >= 1 and <= 4) c.Stamp(Tear, 9, 12 + f);   // the tear rolls down, then is gone
        if (f == 5) c.Stamp(EyesHalf, 8, 9);                // a slow, sad blink
    });

    // Paws wrapped around the pointer, eyes shut, blushing; a heart pops up on the squeeze.
    private static Canvas HugFrame(int f) => SitFrame(c =>
    {
        c.Stamp(EyesHappy, 8, 9);
        c.Stamp(Blush, 8, 13); c.Stamp(Blush, 19, 13);
        int y = new[] { 19, 18, 18, 19 }[f];      // squeeze: pointer and paws lift a pixel
        c.Stamp(Pointer, 12, y);
        c.Stamp(PawBlob, 8, y + 3);
        c.Stamp(PawBlob, 16, y + 3);
        if (f == 1) c.Stamp(HeartBig, 23, 2);
        else if (f == 2) c.Stamp(HeartBig, 23, 1);
        else c.Stamp(HeartSmall, 23, f == 0 ? 4 : 3);
    });

    // Rubbing her head on it: the head tips sideways and back, happy and blushing.
    private static Canvas NudgeFrame(int f)
    {
        var c = new Canvas();
        c.Stamp(SitBody, 0, 17);
        c.Stamp(new[] { "........owwwwwwwwwso" }, 0, 16);   // fill the chest so the tipped head leaves no hole
        var head = SideHead(EyesHappy);
        head.Stamp(Blush, 8, 13); head.Stamp(Blush, 19, 13);
        head.Stamp(new[] { "wwwwwwww" }, 10, 17);
        double[] k = { 0.12, 0.16, 0.2, 0.16 };
        int[] dx = { 0, 0, 1, 1 };
        c.StampCanvas(head.ShearY(13.5, k[f]), dx[f], 0);
        c.Stamp(Swish, 25, 9 + dx[f] + (f == 2 ? 1 : 0));
        return c;
    }

    // Leaning back, both paws gripping the pointer to her right, determined > < eyes.
    private static Canvas TugFrame(int frame, string[]? toy = null)
    {
        int f = new[] { 0, 1, 2, 1 }[frame]; // leans back further, then eases
        var c = new Canvas();
        c.Stamp(SitBody, 0, 17);
        c.Stamp(new[] { "........owwwwwwwwwso" }, 0, 16);
        var head = SideHead(EyesSqueeze);
        head.Stamp(Blush, 8, 13); head.Stamp(Blush, 19, 13);
        head.Stamp(new[] { "wwwwwwww" }, 10, 17);
        c.StampCanvas(head, -1 - f, 0);
        c.Stamp(Enumerable.Repeat("xxxxxxxx", 9).ToArray(), 22, 20);   // tail tucked away so the grip reads
        if (toy == null) c.Stamp(Pointer, 26 - f, 15);
        c.Stamp(PawGrip, 19 - f, 17);
        c.Stamp(PawGrip, 19 - f, 20);
        if (toy != null) c.Stamp(toy, 25 - f, 18);   // held in front of her paws
        return c;
    }

    // Climbing up from below the taskbar: row 31 is the taskbar's top edge; she rises from behind it, paws hooked on the edge.
    private static Canvas ClimbFrame(int f)
    {
        int below = new[] { 25, 22, 18, 14, 10, 6, 3, 0 }[f];
        var c = new Canvas();
        var sit = SitFrame(s => { if (below <= 8) s.Stamp(EyesNarrow, 8, 9); });   // round eyes peeking, then pleased
        c.StampCanvas(sit, 0, below);                    // anything pushed past row 31 is hidden "behind" the taskbar
        if (below > 0)
        {
            c.Stamp(PawBlob, 6, 28);                     // both front paws gripping the edge
            c.Stamp(PawBlob, 16, 28);
        }
        return c;
    }

    // Cheek pinched and pulled to the right (mirrored for left): grumpy brows, squished frown, cheek stretching out.
    private static Canvas PinchFrame(int f) => SitFrame(c =>
    {
        c.Stamp(EyesAngry, 8, 9);
        c.Stamp(MouthFrown, 11, 14);
        c.Stamp(Blush, 8, 13);
        c.Stamp(CheekStretch[f is 1 or 2 ? 1 : 0], 21, 12);
        c.Stamp(Swish, 6, new[] { 9, 10, 11, 10 }[f]);   // a little wobble on the other side
    });

    // Sulking: nose up, eyes shut, pursed pout, puffed blush, anger mark; frame 1 peeks to see if you'll pat her.
    private static Canvas SulkFrame(int f) => SitFrame(c =>
    {
        c.Stamp(EarsFlat, 3, 3);
        bool peek = f >= 3;   // 0-2 nose up (anger mark pulses), 3-5 peeking to see if you'll pat her
        c.Stamp(peek ? EyesPeek : EyesHaughty, 8, 9);
        c.Stamp(MouthPout, 10, 14);
        c.Stamp(Blush, 8, 13); c.Stamp(Blush, 19, 13);
        c.Stamp(AngerMark, 24, f is 1 or 4 ? 2 : 1);
        if (f == 4) c.Stamp(TailFlick, 24, 20);   // tail flicks while she peeks
    });

    private static readonly string[] EyesAside = // pupils all the way to one side
    {
        "wggw____wggw",
        "gehp____gehp",
        "geep____geep",
        "wggw____wggw",
    };

    // An ear flicks twice, then she glances to the side.
    private static Canvas LookAwayFrame(int f) => SitFrame(c =>
    {
        if (f is 0 or 2) c.Stamp(EarTwitchLeft, 4, 3);
        if (f == 3) c.Stamp(EyesAside, 8, 9);
    });

    private static Canvas SmugFrame(int f) => SitFrame(c =>
    {
        c.Stamp(EyesSmug, 8, 9);
        c.Stamp(MouthSmirk, 10, 14);
        c.Stamp(EarTiltRight, 18, 3);
        c.Stamp(f is 1 or 4 ? TailTallFlick : TailTall, 25, 17);
        if (f is 0 or 4) c.Stamp(SparkleSmall, 26, 4);   // sparkle grows, flashes, fades
        if (f == 1) c.Stamp(SparkleBig, 26, 2);
        if (f == 2) c.Stamp(SparkleSmall, 26, 3);
    });

    // ------------------------------------------------------------------ canvas

    internal sealed class Canvas
    {
        private readonly char[,] _px = new char[Size, Size];

        public Canvas()
        {
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    _px[x, y] = '.';
        }

        public char this[int x, int y]
        {
            get => (x < 0 || y < 0 || x >= Size || y >= Size) ? '.' : _px[x, y];
            set { if (x >= 0 && y >= 0 && x < Size && y < Size) _px[x, y] = value; }
        }

        public void Stamp(string[] rows, int dx, int dy)
        {
            for (int r = 0; r < rows.Length; r++)
            {
                var row = rows[r];
                for (int i = 0; i < row.Length; i++)
                {
                    char ch = row[i];
                    if (ch is '.' or '_' or ' ') continue;
                    this[dx + i, dy + r] = ch == 'x' ? '.' : ch;
                }
            }
        }

        public void StampCanvas(Canvas other, int dx, int dy)
        {
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    char ch = other._px[x, y];
                    if (ch != '.') this[x + dx, y + dy] = ch;
                }
        }

        /// <summary>Vertical shear around column cx: column x moves by round((x-cx)*k) rows (a cheap pixel "tilt").</summary>
        public Canvas ShearY(double cx, double k)
        {
            var res = new Canvas();
            for (int x = 0; x < Size; x++)
            {
                int off = (int)Math.Round((x - cx) * k, MidpointRounding.AwayFromZero);
                for (int y = 0; y < Size; y++)
                {
                    char ch = _px[x, y];
                    if (ch != '.') res[x, y + off] = ch;
                }
            }
            return res;
        }

        public uint[] Pixels()
        {
            var p = new uint[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    p[y * Size + x] = ColorOf(_px[x, y]);
            return p;
        }
    }
}
