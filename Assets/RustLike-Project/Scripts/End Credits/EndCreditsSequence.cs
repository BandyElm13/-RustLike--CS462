using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The end credits themselves. Started by EndCreditsDirector; you don't add this to anything.
///
/// A full-screen hologram "flight log" drawn above everything (even the scene fade):
///   space backdrop (nebula, drifting stars, the planet falling away below), letterbox bars with an altitude
///   read-out, scanlines and the odd glitch, all in the game's orange hologram style and menu font.
///   MISSION COMPLETE + final score  >  RUSTLIKE  >  Devs  >  Roles  >  THANKS FOR PLAYING  >  Main Menu.
/// The screenshots in the EndCredits folder pop in (hologram frame, scale punch, flash), hold, and fade out
/// on alternating sides of the credit column so they never cover the names.
/// Any key or Esc (after a short delay) skips to Thanks for Playing. Runs on unscaled time.
/// </summary>
public class EndCreditsSequence : MonoBehaviour
{
    /// <summary>Above the scene fade (32000), so the Hub never shows through.</summary>
    public const int SortingOrder = 32760;

    // ------------------------------------------------------------------ the credits (exact text)

    private const string GameTitle = "RUSTLIKE";
    private static readonly string[] Devs = { "Caleb Gillis", "Tyler Harvey", "Scott Hendren", "Gideon Rank", "Leif Rush" };
    private static readonly string[] RoleTitles = { "Team Lead", "Programming", "Modeling", "Design (UI / Systems)", "Art / Music" };
    private static readonly string[] RoleNames = { "Scott", "Caleb, Leif, Tyler, Scott", "Gideon, Leif, Tyler", "Leif, Gideon", "Caleb, Leif, Tyler" };

    // ------------------------------------------------------------------ look

    private static readonly Color Orange = new Color(1f, 0.5372549f, 0f, 1f);
    private static readonly Color DimOrange = new Color(1f, 0.5372549f, 0f, 0.55f);
    private static readonly Color Bright = new Color(1f, 0.82f, 0.5f, 1f);
    private static readonly Color GhostRed = new Color(1f, 0.18f, 0.05f, 0.35f);
    private const string ScrambleGlyphs = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    private const float BarHeight = 92f;
    private static readonly Vector2 PhotoSize = new Vector2(600f, 338f);
    private const float ColumnHalf = 330f; // credit text stays within +-330 of the centre

    // ------------------------------------------------------------------ setup

    private EndCreditsDirector director;
    private bool fadeFromScene;
    private float startDelay;
    private int finalScore;
    private string[] contributions;
    private bool team;
    private string introLine;
    private TMP_FontAsset font;

    private RectTransform canvas, world, photoLayer, stage, fxLayer, topBar, bottomBar;
    private CanvasGroup worldGroup, barsGroup;
    private Image backing, curtain;
    private RawImage nebula, starsFar, starsNear, scanlines;
    private RectTransform planet;
    private TextMeshProUGUI altitudeText, hintText, scoreText;
    private readonly List<Image> slices = new List<Image>();

    private sealed class Ghost { public TextMeshProUGUI main, ghost; }
    private readonly List<Ghost> ghosts = new List<Ghost>();
    private readonly List<CanvasGroup> liveCards = new List<CanvasGroup>();
    private readonly List<CanvasGroup> livePhotos = new List<CanvasGroup>();

    private float creditsStart = -1f;   // unscaled time the credits became visible
    private float glitchUntil, nextGlitch, nextSliceStep;
    private float altitude, scanScroll, starScroll;
    private bool skip, inThanks, leaving;
    private float thanksStart;
    private bool leaveEarly;
    private Coroutine photoRoutine;
    private AudioSource music;

    /// <summary>
    /// Start the credits. fadeFromScene = fade in over the live scene (teammate boarded); false = the screen is
    /// already black (our own take-off), so start opaque. delay = seconds before fading in.
    /// </summary>
    public static EndCreditsSequence Play(EndCreditsDirector director, bool fadeFromScene, float delay, int score, bool team, string introLine)
    {
        GameObject go = new GameObject("End Credits");
        DontDestroyOnLoad(go);
        EndCreditsSequence s = go.AddComponent<EndCreditsSequence>();
        s.director = director;
        s.fadeFromScene = fadeFromScene;
        s.startDelay = Mathf.Max(0f, delay);
        s.finalScore = score;
        s.team = team;
        s.introLine = introLine;
        s.contributions = team ? MultiplayerSession.ContributionLines() : null;
        s.Build();               // built now so the very next frame is already covered
        s.StartCoroutine(s.Run());
        return s;
    }

    private float CardSeconds => director != null ? director.CardSeconds : 4.5f;
    private float PhotoSeconds => director != null ? director.PhotoSeconds : 4f;
    private float ThanksSeconds => director != null ? director.ThanksSeconds : 6f;

    // ------------------------------------------------------------------ build

    private void Build()
    {
        font = EndCreditsDirector.Font != null ? EndCreditsDirector.Font : HoloPanel.FindFont();
        canvas = (RectTransform)HoloPanel.CreateCanvas(transform, "EndCredits_Canvas", SortingOrder);

        backing = HoloPanel.NewImage("Backing", canvas, new Color(0f, 0f, 0f, fadeFromScene ? 0f : 1f), null);
        HoloPanel.Stretch(backing.rectTransform, 0f);

        // space backdrop
        world = HoloPanel.NewRect("World", canvas);
        HoloPanel.Stretch(world, 0f);
        worldGroup = world.gameObject.AddComponent<CanvasGroup>();
        worldGroup.alpha = 0f;
        worldGroup.blocksRaycasts = false;

        nebula = Raw("Nebula", world, NebulaTexture(), new Color(1f, 1f, 1f, 0.75f));
        nebula.uvRect = new Rect(0f, 0.05f, 0.8f, 0.8f);
        starsFar = Raw("StarsFar", world, StarTexture(ref starFarTex, 1024, 512, 700, 11), new Color(1f, 1f, 1f, 0.55f));
        starsNear = Raw("StarsNear", world, StarTexture(ref starNearTex, 1024, 512, 160, 23), new Color(1f, 0.92f, 0.85f, 0.9f));

        Image planetImg = HoloPanel.NewImage("Planet", world, Color.white, PlanetSprite());
        planet = planetImg.rectTransform;
        HoloPanel.Center(planet, new Vector2(0f, -1280f), new Vector2(2600f, 2600f));

        RawImage vignette = Raw("Vignette", world, VignetteTexture(), Color.white);
        vignette.uvRect = new Rect(0f, 0f, 1f, 1f);

        photoLayer = HoloPanel.NewRect("Photos", canvas);
        HoloPanel.Stretch(photoLayer, 0f);
        stage = HoloPanel.NewRect("Credits", canvas);
        HoloPanel.Stretch(stage, 0f);

        fxLayer = HoloPanel.NewRect("Glitch", canvas);
        HoloPanel.Stretch(fxLayer, 0f);
        for (int i = 0; i < 4; i++)
        {
            Image s = HoloPanel.NewImage("Slice", fxLayer, new Color(Orange.r, Orange.g, Orange.b, 0.12f), null);
            s.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            s.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            s.rectTransform.sizeDelta = new Vector2(0f, 6f);
            s.enabled = false;
            slices.Add(s);
        }

        scanlines = Raw("Scanlines", canvas, ScanTexture(), new Color(Orange.r, Orange.g, Orange.b, 0.07f));

        BuildBars();

        curtain = HoloPanel.NewImage("Curtain", canvas, new Color(0f, 0f, 0f, 0f), null);
        HoloPanel.Stretch(curtain.rectTransform, 0f);

        AudioClip clip = director != null ? director.CreditsMusic : null;
        if (clip != null)
        {
            music = gameObject.AddComponent<AudioSource>();
            music.clip = clip;
            music.loop = true;
            music.playOnAwake = false;
            music.ignoreListenerPause = true;
            music.spatialBlend = 0f;
            music.volume = 0f;
        }

        nextGlitch = Time.unscaledTime + 2f;
    }

    private void BuildBars()
    {
        RectTransform bars = HoloPanel.NewRect("Letterbox", canvas);
        HoloPanel.Stretch(bars, 0f);
        barsGroup = bars.gameObject.AddComponent<CanvasGroup>();
        barsGroup.blocksRaycasts = false;

        topBar = Bar(bars, "Top", true);
        bottomBar = Bar(bars, "Bottom", false);

        TextMeshProUGUI log = BarText(topBar, "Log", GameTitle + "  //  FLIGHT LOG", TextAlignmentOptions.Left);
        log.color = DimOrange;
        altitudeText = BarText(topBar, "Altitude", "ALT 0000.0 KM", TextAlignmentOptions.Right);
        hintText = BarText(bottomBar, "Hint", "", TextAlignmentOptions.Left);
        hintText.color = new Color(Bright.r, Bright.g, Bright.b, 0f);
        scoreText = BarText(bottomBar, "Score", (team ? "TEAM SCORE  " : "FINAL SCORE  ") + finalScore.ToString("N0"), TextAlignmentOptions.Right);
        scoreText.color = DimOrange;
    }

    private RectTransform Bar(RectTransform parent, string name, bool top)
    {
        Image bar = HoloPanel.NewImage(name + "Bar", parent, Color.black, null);
        RectTransform r = bar.rectTransform;
        r.anchorMin = new Vector2(0f, top ? 1f : 0f);
        r.anchorMax = new Vector2(1f, top ? 1f : 0f);
        r.pivot = new Vector2(0.5f, top ? 1f : 0f);
        r.sizeDelta = new Vector2(0f, BarHeight);
        r.anchoredPosition = new Vector2(0f, top ? BarHeight : -BarHeight); // slides in

        Image edge = HoloPanel.NewImage("Edge", r, new Color(Orange.r, Orange.g, Orange.b, 0.55f), null);
        edge.rectTransform.anchorMin = new Vector2(0f, top ? 0f : 1f);
        edge.rectTransform.anchorMax = new Vector2(1f, top ? 0f : 1f);
        edge.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        edge.rectTransform.sizeDelta = new Vector2(0f, 2f);
        edge.rectTransform.anchoredPosition = Vector2.zero;
        return r;
    }

    private TextMeshProUGUI BarText(RectTransform bar, string name, string text, TextAlignmentOptions align)
    {
        TextMeshProUGUI t = HoloPanel.NewText(bar, name, text, 22f, Orange, font);
        t.alignment = align;
        t.characterSpacing = 10f;
        RectTransform r = t.rectTransform;
        r.anchorMin = new Vector2(0f, 0f);
        r.anchorMax = new Vector2(1f, 1f);
        r.offsetMin = new Vector2(70f, 0f);
        r.offsetMax = new Vector2(-70f, 0f);
        return t;
    }

    // ------------------------------------------------------------------ main timeline

    private IEnumerator Run()
    {
        // 1) Cover the screen.
        if (fadeFromScene)
        {
            for (float t = 0f; t < startDelay; t += Time.unscaledDeltaTime) yield return null;
            for (float t = 0f; t < 1.25f; t += Time.unscaledDeltaTime)
            {
                backing.color = new Color(0f, 0f, 0f, Smooth(t / 1.25f));
                yield return null;
            }
        }
        backing.color = Color.black;
        creditsStart = Time.unscaledTime;

        if (music != null)
        {
            music.Play();
            StartCoroutine(FadeMusic(MusicTarget(), 2.5f));
        }

        // 2) Space backdrop fades up, letterbox slides in.
        StartCoroutine(BarsIn());
        for (float t = 0f; t < 1.4f; t += Time.unscaledDeltaTime)
        {
            worldGroup.alpha = Smooth(t / 1.4f);
            yield return null;
        }
        worldGroup.alpha = 1f;

        // 3) Mission complete + score.
        if (!skip) yield return Show(IntroCard(), CardSeconds + 1f);

        // 3b) Multiplayer: each player's points, then the rest of the credits.
        if (!skip && contributions != null && contributions.Length > 0)
            yield return Show(ContributionsCard(), CardSeconds);

        // 4) Title (on its own: it is wide).
        if (!skip) yield return Show(TitleCard(), CardSeconds + 0.5f);

        // Photos run alongside the devs and roles. If there are many, the cards stay a little longer.
        List<Texture2D> photos = EndCreditsPhotos.LoadAll();
        float devsHold = CardSeconds * 1.6f, roleHold = CardSeconds;
        float baseWindow = devsHold + RoleTitles.Length * roleHold;
        float stretch = photos.Count > 0 ? Mathf.Max(1f, photos.Count * PhotoSeconds * 0.6f / baseWindow) : 1f;
        devsHold *= stretch; roleHold *= stretch;
        float window = baseWindow * stretch + (RoleTitles.Length + 1) * 1.3f; // + card in/out time
        if (!skip && photos.Count > 0) photoRoutine = StartCoroutine(PhotoTrack(photos, window));

        // 5) Devs.
        if (!skip) yield return Show(DevsCard(), devsHold);

        // 6) Roles (a "ROLES" header stays up while each role card plays).
        if (!skip)
        {
            CanvasGroup header = RolesHeader();
            StartCoroutine(AnimateIn(header));
            for (int i = 0; i < RoleTitles.Length && !skip; i++)
                yield return Show(RoleCard(RoleTitles[i], RoleNames[i]), roleHold);
            yield return AnimateOut(header, skip);
        }

        // 7) Clear the stage (also where a skip lands).
        if (photoRoutine != null) { StopCoroutine(photoRoutine); photoRoutine = null; }
        yield return ClearStage();

        // 8) Thanks for Playing.
        inThanks = true;
        thanksStart = Time.unscaledTime;
        CanvasGroup thanks = ThanksCard();
        yield return AnimateIn(thanks);
        float hold = skip ? Mathf.Min(ThanksSeconds, 3.5f) : ThanksSeconds;
        while (Time.unscaledTime - thanksStart < hold && !leaveEarly) yield return null;

        // 9) Fade out and go to the Main Menu.
        yield return Leave();
    }

    private IEnumerator BarsIn()
    {
        for (float t = 0f; t < 0.9f; t += Time.unscaledDeltaTime)
        {
            float k = 1f - EaseOutCubic(t / 0.9f);
            topBar.anchoredPosition = new Vector2(0f, BarHeight * k);
            bottomBar.anchoredPosition = new Vector2(0f, -BarHeight * k);
            yield return null;
        }
        topBar.anchoredPosition = Vector2.zero;
        bottomBar.anchoredPosition = Vector2.zero;
    }

    private IEnumerator Show(CanvasGroup card, float hold)
    {
        yield return AnimateIn(card);
        float end = Time.unscaledTime + hold;
        while (Time.unscaledTime < end && !skip) yield return null;
        yield return AnimateOut(card, skip);
    }

    private IEnumerator ClearStage()
    {
        List<CanvasGroup> all = new List<CanvasGroup>(liveCards);
        all.AddRange(livePhotos);
        if (all.Count == 0) yield break;
        Glitch(0.15f);
        float[] from = new float[all.Count];
        for (int i = 0; i < all.Count; i++) from[i] = all[i] != null ? all[i].alpha : 0f;
        for (float t = 0f; t < 0.35f; t += Time.unscaledDeltaTime)
        {
            for (int i = 0; i < all.Count; i++) if (all[i] != null) all[i].alpha = from[i] * (1f - t / 0.35f);
            yield return null;
        }
        foreach (CanvasGroup g in all) if (g != null) Destroy(g.gameObject);
        liveCards.Clear();
        livePhotos.Clear();
    }

    private IEnumerator Leave()
    {
        leaving = true;
        for (float t = 0f; t < 1.4f; t += Time.unscaledDeltaTime)
        {
            curtain.color = new Color(0f, 0f, 0f, Smooth(t / 1.4f));
            if (music != null) music.volume = MusicTarget() * (1f - t / 1.4f);
            yield return null;
        }
        curtain.color = Color.black;
        if (music != null) music.Stop();

        string menu = director != null ? director.MainMenuScene : "Main Menu";
        if (director != null) director.PrepareLeave();
        // Same session, back to the lobby. Solo still loads the main menu below.
        if (MultiplayerSession.InGame)
        {
            MultiplayerSession.ReturnToLobby();
        }
        else if (Application.CanStreamedLevelBeLoaded(menu))
        {
            LoadingScreen.Load(menu);
        }
        else
        {
            Debug.LogError($"EndCredits: scene '{menu}' can't be loaded. Check 'Main Menu Scene' on EndCreditsDirector matches the scene " +
                           "name exactly and that it is in File > Build Profiles > Scene List. Loading the first scene instead.", this);
            LoadingScreen.Load(0);
        }

        // Let the menu open under the black, then reveal it.
        yield return null;
        while (LoadingScreen.IsLoading) yield return null;
        backing.enabled = false;
        world.gameObject.SetActive(false);
        photoLayer.gameObject.SetActive(false);
        stage.gameObject.SetActive(false);
        fxLayer.gameObject.SetActive(false);
        scanlines.enabled = false;
        barsGroup.gameObject.SetActive(false);
        for (float t = 0f; t < 0.8f; t += Time.unscaledDeltaTime)
        {
            curtain.color = new Color(0f, 0f, 0f, 1f - Smooth(t / 0.8f));
            yield return null;
        }
        if (director != null) director.EndingFinished();
        Destroy(gameObject);
    }

    // ------------------------------------------------------------------ cards

    private CanvasGroup NewCard(string name)
    {
        RectTransform r = HoloPanel.NewRect(name, stage);
        HoloPanel.Center(r, new Vector2(0f, 10f), new Vector2(1920f, 1080f));
        CanvasGroup g = r.gameObject.AddComponent<CanvasGroup>();
        g.alpha = 0f;
        g.blocksRaycasts = false;
        liveCards.Add(g);
        return g;
    }

    private CanvasGroup IntroCard()
    {
        CanvasGroup card = NewCard("MissionComplete");
        string tag = string.IsNullOrEmpty(introLine) ? "TRANSMISSION RECEIVED" : introLine.ToUpperInvariant();
        AddText(card, tag, 22f, DimOrange, 150f, 1100f, 22f, 0.0f, false);
        AddText(card, "MISSION COMPLETE", 96f, Orange, 60f, 1500f, 14f, 0.15f, true);
        AddLine(card, -12f, 1000f, 0.45f);
        AddCounter(card, team ? "TEAM SCORE  " : "FINAL SCORE  ", finalScore, 40f, -72f, 0.7f);
        AddText(card, "RETURNING TO ORBIT", 24f, DimOrange, -135f, 1100f, 18f, 1.3f, false);
        return card;
    }

    private CanvasGroup ContributionsCard()
    {
        CanvasGroup card = NewCard("Contributions");
        int n = contributions != null ? contributions.Length : 0;
        float top = 40f + n * 36f;
        AddText(card, "CONTRIBUTIONS", 32f, DimOrange, top + 50f, 800f, 16f, 0f, false);
        AddLine(card, top + 18f, 360f, 0.15f);
        for (int i = 0; i < n; i++)
            AddText(card, contributions[i], 48f, Orange, top - 40f - i * 72f, 1200f, 4f, 0.3f + i * 0.22f, true);
        return card;
    }

    private CanvasGroup TitleCard()
    {
        CanvasGroup card = NewCard("Title");
        TextMeshProUGUI title = AddText(card, GameTitle, 170f, Orange, 25f, 1400f, 10f, 0.1f, true);
        AddLine(card, -88f, 720f, 0.5f);
        StartCoroutine(Track(title, 10f, 34f, CardSeconds * 2f)); // slow cinematic letter-spacing drift
        return card;
    }

    private CanvasGroup DevsCard()
    {
        CanvasGroup card = NewCard("Devs");
        AddText(card, "Devs", 30f, DimOrange, 235f, 600f, 30f, 0f, false);
        AddLine(card, 205f, 260f, 0.2f);
        for (int i = 0; i < Devs.Length; i++)
            AddText(card, Devs[i], 56f, Orange, 125f - i * 76f, ColumnHalf * 2f, 6f, 0.35f + i * 0.3f, true);
        return card;
    }

    private CanvasGroup RolesHeader()
    {
        CanvasGroup card = NewCard("RolesHeader");
        AddText(card, "Roles", 30f, DimOrange, 250f, 600f, 30f, 0f, false);
        AddLine(card, 220f, 260f, 0.2f);
        return card;
    }

    private CanvasGroup RoleCard(string role, string names)
    {
        CanvasGroup card = NewCard("Role_" + role);
        AddText(card, role, 32f, Bright, 70f, ColumnHalf * 2f, 14f, 0f, false);
        AddLine(card, 36f, 220f, 0.15f);
        AddText(card, names, 60f, Orange, -35f, ColumnHalf * 2f, 6f, 0.3f, true);
        return card;
    }

    private CanvasGroup ThanksCard()
    {
        CanvasGroup card = NewCard("ThanksForPlaying");
        AddText(card, "THANKS FOR PLAYING", 104f, Orange, 35f, 1500f, 10f, 0.1f, true);
        AddLine(card, -42f, 1100f, 0.6f);
        AddText(card, GameTitle, 30f, DimOrange, -100f, 900f, 40f, 1.0f, false);
        return card;
    }

    // Card contents animate in (decode / line sweep / count-up) in AnimateIn, using these records.
    private sealed class Element
    {
        public TextMeshProUGUI text;
        public string final;
        public float delay;
        public RectTransform line;
        public float lineWidth;
        public string counterLabel;
        public int counterTo;
    }
    private readonly Dictionary<CanvasGroup, List<Element>> elements = new Dictionary<CanvasGroup, List<Element>>();

    private List<Element> ElementsOf(CanvasGroup card)
    {
        if (!elements.TryGetValue(card, out List<Element> list)) elements[card] = list = new List<Element>();
        return list;
    }

    private TextMeshProUGUI AddText(CanvasGroup card, string text, float size, Color color, float y, float width, float spacing, float delay, bool ghost)
    {
        TextMeshProUGUI g = null;
        if (ghost)
        {
            g = HoloPanel.NewText(card.transform, "Ghost", "", size, GhostRed, font);
            Fit(g, y, width, size, spacing);
        }
        TextMeshProUGUI t = HoloPanel.NewText(card.transform, "Text", "", size, color, font);
        Fit(t, y, width, size, spacing);
        if (g != null) ghosts.Add(new Ghost { main = t, ghost = g });
        ElementsOf(card).Add(new Element { text = t, final = text, delay = delay });
        return t;
    }

    private static void Fit(TextMeshProUGUI t, float y, float width, float size, float spacing)
    {
        HoloPanel.Center(t.rectTransform, new Vector2(0f, y), new Vector2(width, size * 1.4f));
        t.characterSpacing = spacing;
        t.enableAutoSizing = true;           // long lines shrink instead of running under the photos
        t.fontSizeMax = size;
        t.fontSizeMin = size * 0.5f;
    }

    private void AddLine(CanvasGroup card, float y, float width, float delay)
    {
        Image line = HoloPanel.NewImage("Line", card.transform, new Color(Orange.r, Orange.g, Orange.b, 0.7f), null);
        HoloPanel.Center(line.rectTransform, new Vector2(0f, y), new Vector2(0f, 2f));
        Image glow = HoloPanel.NewImage("Glow", line.rectTransform, new Color(Orange.r, Orange.g, Orange.b, 0.18f), null);
        HoloPanel.Stretch(glow.rectTransform, 0f);
        glow.rectTransform.offsetMin = new Vector2(0f, -3f);
        glow.rectTransform.offsetMax = new Vector2(0f, 3f);
        ElementsOf(card).Add(new Element { line = line.rectTransform, lineWidth = width, delay = delay });
    }

    private void AddCounter(CanvasGroup card, string label, int to, float size, float y, float delay)
    {
        TextMeshProUGUI t = HoloPanel.NewText(card.transform, "Counter", "", size, Bright, font);
        Fit(t, y, 1100f, size, 8f);
        ElementsOf(card).Add(new Element { text = t, counterLabel = label, counterTo = to, delay = delay });
    }

    private IEnumerator AnimateIn(CanvasGroup card)
    {
        if (card == null) yield break;
        List<Element> list = ElementsOf(card);
        float start = Time.unscaledTime;
        float done = 0.4f;
        foreach (Element e in list)
            done = Mathf.Max(done, e.delay + (e.line != null ? 0.6f : e.counterLabel != null ? 1.4f : DecodeTime(e.final)));
        Glitch(0.12f);

        while (true)
        {
            float t = Time.unscaledTime - start;
            bool finish = skip && !inThanks;
            card.alpha = finish ? card.alpha : Mathf.Clamp01(t / 0.35f);
            foreach (Element e in list)
            {
                float lt = finish ? 99f : t - e.delay;
                if (e.line != null)
                {
                    e.line.sizeDelta = new Vector2(e.lineWidth * EaseOutCubic(Mathf.Clamp01(lt / 0.6f)), 2f);
                }
                else if (e.counterLabel != null)
                {
                    float k = EaseOutCubic(Mathf.Clamp01(lt / 1.4f));
                    e.text.text = lt < 0f ? "" : e.counterLabel + Mathf.RoundToInt(e.counterTo * k).ToString("N0");
                }
                else
                {
                    e.text.text = lt < 0f ? "" : Decode(e.final, Mathf.Clamp01(lt / DecodeTime(e.final)));
                }
            }
            if (finish || t >= done) break;
            yield return null;
        }
        foreach (Element e in list)
        {
            if (e.text != null) e.text.text = e.counterLabel != null ? e.counterLabel + e.counterTo.ToString("N0") : e.final;
            if (e.line != null) e.line.sizeDelta = new Vector2(e.lineWidth, 2f);
        }
    }

    private IEnumerator AnimateOut(CanvasGroup card, bool fast)
    {
        if (card == null) yield break;
        Glitch(0.12f);
        float dur = fast ? 0.25f : 0.55f;
        float from = card.alpha;
        RectTransform r = (RectTransform)card.transform;
        Vector2 pos = r.anchoredPosition;
        for (float t = 0f; t < dur; t += Time.unscaledDeltaTime)
        {
            if (card == null) yield break;
            float k = t / dur;
            card.alpha = from * (1f - k);
            r.anchoredPosition = pos + new Vector2(0f, 14f * EaseOutCubic(k));
            yield return null;
        }
        liveCards.Remove(card);
        elements.Remove(card);
        if (card != null) Destroy(card.gameObject);
    }

    private IEnumerator Track(TextMeshProUGUI text, float from, float to, float seconds)
    {
        for (float t = 0f; t < seconds && text != null; t += Time.unscaledDeltaTime)
        {
            text.characterSpacing = Mathf.Lerp(from, to, Smooth(t / seconds));
            yield return null;
        }
    }

    private static float DecodeTime(string s) => 0.45f + (s != null ? s.Length : 0) * 0.02f;

    // "Hologram decode": the text resolves left to right out of random glyphs.
    private static string Decode(string final, float p)
    {
        if (string.IsNullOrEmpty(final) || p >= 1f) return final;
        int shown = Mathf.FloorToInt(final.Length * p);
        System.Text.StringBuilder sb = new System.Text.StringBuilder(final.Length + 32);
        sb.Append(final, 0, shown);
        sb.Append("<color=#FF890088>");
        for (int i = shown; i < final.Length; i++)
        {
            char c = final[i];
            sb.Append(c == ' ' ? ' ' : ScrambleGlyphs[Random.Range(0, ScrambleGlyphs.Length)]);
        }
        sb.Append("</color>");
        return sb.ToString();
    }

    // ------------------------------------------------------------------ photos

    private IEnumerator PhotoTrack(List<Texture2D> photos, float window)
    {
        int n = photos.Count;
        float interval = Mathf.Max(PhotoSeconds * 0.6f, (window - PhotoSeconds * 0.5f) / n);
        float shown = Mathf.Max(PhotoSeconds, Mathf.Min(interval * 1.15f, PhotoSeconds * 1.75f));
        yield return WaitUnscaled(0.3f);
        for (int i = 0; i < n && !skip; i++)
        {
            int side = i % 2 == 0 ? -1 : 1; // left, right, left...
            StartCoroutine(ShowPhoto(photos[i], i, n, side, shown));
            yield return WaitUnscaled(interval);
        }
    }

    private IEnumerator ShowPhoto(Texture2D tex, int index, int count, int side, float seconds)
    {
        if (tex == null) yield break;

        RectTransform holder = HoloPanel.NewRect("Photo_" + tex.name, photoLayer);
        // Fit beside the credit column: full size on 16:9, smaller on narrow screens.
        float half = canvas.rect.width > 10f ? canvas.rect.width * 0.5f : 960f;
        float room = half - ColumnHalf - 35f;
        float fit = Mathf.Clamp(room / PhotoSize.x, 0.5f, 1f);
        float x = ColumnHalf + 10f + PhotoSize.x * fit * 0.5f + Mathf.Max(0f, room - PhotoSize.x * fit) * 0.5f;
        float y = 30f + ((index * 37) % 3 - 1) * 34f; // a little vertical variety
        HoloPanel.Center(holder, new Vector2(side * x, y), PhotoSize + new Vector2(0f, 60f));
        holder.localRotation = Quaternion.Euler(0f, 0f, -side * 1.6f);
        CanvasGroup group = holder.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        livePhotos.Add(group);

        HoloPanel frame = HoloPanel.Create(holder, "Frame", PhotoSize);
        frame.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 15f);
        frame.flicker = 0.05f;
        frame.edgeGlow = 0.5f;
        frame.panelOpacity = 0.9f;
        frame.glitchInterval = new Vector2(2f, 5f);

        RawImage pic = HoloPanel.NewRect("Picture", frame.Content).gameObject.AddComponent<RawImage>();
        pic.raycastTarget = false;
        pic.texture = tex;
        HoloPanel.Stretch(pic.rectTransform, 5f);
        Rect fill = FillRect(tex, PhotoSize);
        pic.uvRect = fill;

        RawImage lines = Raw("Scan", frame.Content, ScanTexture(), new Color(Orange.r, Orange.g, Orange.b, 0.16f));
        Image tint = HoloPanel.NewImage("Tint", frame.Content, new Color(Orange.r, Orange.g, Orange.b, 0.06f), null);
        HoloPanel.Stretch(tint.rectTransform, 5f);
        Image flash = HoloPanel.NewImage("Flash", frame.Content, new Color(1f, 0.85f, 0.6f, 0.8f), null);
        HoloPanel.Stretch(flash.rectTransform, 0f);

        TextMeshProUGUI caption = HoloPanel.NewText(holder, "Caption", $"LOG {index + 1:00} / {count:00}", 20f, DimOrange, font);
        caption.characterSpacing = 14f;
        HoloPanel.Center(caption.rectTransform, new Vector2(0f, -PhotoSize.y * 0.5f - 10f), new Vector2(PhotoSize.x, 30f));

        const float popTime = 0.4f, outTime = 0.65f;
        float drift = side * 0.03f;
        frame.Glitch();
        bool glitched = false;
        float start = Time.unscaledTime;

        while (true)
        {
            if (holder == null) yield break;
            float t = Time.unscaledTime - start;
            bool outPhase = t >= seconds - outTime || skip;
            if (outPhase) break;

            // pop: scale punch with a bright flash
            float p = Mathf.Clamp01(t / popTime);
            holder.localScale = Vector3.one * (fit * Mathf.LerpUnclamped(0.55f, 1f, EaseOutBack(p)));
            group.alpha = Mathf.Clamp01(t / 0.15f);
            flash.color = new Color(1f, 0.85f, 0.6f, 0.8f * (1f - Mathf.Clamp01(t / 0.3f)));
            if (!glitched && t > 0.25f) { glitched = true; frame.Glitch(); }

            // slow push-in on the picture
            float z = Mathf.Lerp(1f, 0.9f, t / seconds);
            Vector2 size = new Vector2(fill.width * z, fill.height * z);
            Vector2 center = new Vector2(fill.center.x + drift * (t / seconds), fill.center.y);
            pic.uvRect = new Rect(center - size * 0.5f, size);
            lines.uvRect = new Rect(0f, Mathf.Repeat(Time.unscaledTime * 0.8f, 1f), 1f, PhotoSize.y / 4f);
            yield return null;
        }

        // fade, then a quick CRT "switch-off" collapse
        frame.Glitch();
        float from = group.alpha;
        Vector3 baseScale = holder.localScale;
        float dur = skip ? 0.25f : outTime;
        for (float t = 0f; t < dur; t += Time.unscaledDeltaTime)
        {
            if (holder == null) yield break;
            float k = t / dur;
            group.alpha = from * (1f - Smooth(k));
            float c = Mathf.Clamp01((k - 0.55f) / 0.45f);
            holder.localScale = new Vector3(baseScale.x * (1f + 0.06f * c), baseScale.y * Mathf.Lerp(1f, 0.03f, c), 1f);
            yield return null;
        }
        livePhotos.Remove(group);
        if (holder != null) Destroy(holder.gameObject);
    }

    // Crop the picture to fill the frame without stretching.
    private static Rect FillRect(Texture2D tex, Vector2 frame)
    {
        float texAspect = tex.height > 0 ? (float)tex.width / tex.height : 1f;
        float frameAspect = frame.x / frame.y;
        float w = 1f, h = 1f;
        if (texAspect > frameAspect) w = frameAspect / texAspect;
        else h = texAspect / frameAspect;
        return new Rect(0.5f - w * 0.5f, 0.5f - h * 0.5f, w, h);
    }

    // ------------------------------------------------------------------ every frame: input + ambience

    private void Update()
    {
        float now = Time.unscaledTime;
        float dt = Time.unscaledDeltaTime;

        // ship climbing away: stars stream down, the planet falls out of view, altitude goes up
        starScroll += dt;
        if (starsFar != null) starsFar.uvRect = new Rect(starScroll * 0.002f, starScroll * 0.006f, 1.6f, 0.9f);
        if (starsNear != null) starsNear.uvRect = new Rect(-starScroll * 0.003f, starScroll * 0.02f, 1.2f, 0.675f);
        if (nebula != null) nebula.uvRect = new Rect(0.05f + Mathf.Sin(starScroll * 0.02f) * 0.05f, 0.05f + starScroll * 0.0012f % 0.15f, 0.8f, 0.8f);
        if (creditsStart > 0f && planet != null)
        {
            float since = now - creditsStart;
            planet.anchoredPosition = new Vector2(0f, -1280f - since * 8f - since * since * 0.03f);
            altitude += dt * (2f + since * 0.9f);
            altitudeText.text = $"ALT {altitude:0000.0} KM";
        }
        scanScroll = Mathf.Repeat(scanScroll + dt * 0.6f, 1f);
        if (scanlines != null) scanlines.uvRect = new Rect(0f, scanScroll, 1f, 1080f / 4f);

        UpdateGlitch(now);
        UpdateSkip(now);
    }

    private void UpdateSkip(float now)
    {
        if (leaving || creditsStart < 0f || director == null || !director.AllowSkip)
        {
            if (hintText != null) hintText.color = new Color(Bright.r, Bright.g, Bright.b, 0f);
            return;
        }

        bool canSkip = now - creditsStart >= director.SkipDelaySeconds;
        bool canLeave = inThanks && now - thanksStart >= 1.5f;
        string hint = inThanks ? (canLeave ? "PRESS ANY KEY TO CONTINUE" : "") : (canSkip && !skip ? "PRESS ANY KEY TO SKIP" : "");
        if (hintText.text != hint) hintText.text = hint;
        hintText.color = new Color(Bright.r, Bright.g, Bright.b, 0.45f + 0.3f * Mathf.Sin(now * 3f));

        if (!PressedSkip()) return;
        if (inThanks) { if (canLeave) leaveEarly = true; }
        else if (canSkip) skip = true;
    }

    // Any key or Esc. Mouse clicks don't count (the player may still be holding fire).
    private static bool PressedSkip()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) return true;
        if (!Input.anyKeyDown) return false;
        return !(Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2));
    }

    private void Glitch(float seconds)
    {
        glitchUntil = Mathf.Max(glitchUntil, Time.unscaledTime + seconds);
    }

    private void UpdateGlitch(float now)
    {
        if (now >= nextGlitch)
        {
            Glitch(0.13f);
            nextGlitch = now + Random.Range(2.5f, 6.5f);
        }
        bool on = now < glitchUntil;

        if (on && now >= nextSliceStep)
        {
            nextSliceStep = now + 0.035f;
            foreach (Image s in slices)
            {
                s.enabled = Random.value < 0.75f;
                s.rectTransform.anchoredPosition = new Vector2(Random.Range(-40f, 40f), Random.Range(-420f, 420f));
                s.rectTransform.sizeDelta = new Vector2(0f, Random.Range(2f, 14f));
            }
        }
        else if (!on)
        {
            foreach (Image s in slices) if (s.enabled) s.enabled = false;
        }

        for (int i = ghosts.Count - 1; i >= 0; i--)
        {
            Ghost g = ghosts[i];
            if (g.main == null || g.ghost == null) { ghosts.RemoveAt(i); continue; }
            if (g.ghost.text != g.main.text) g.ghost.text = g.main.text;
            g.ghost.characterSpacing = g.main.characterSpacing;
            Vector2 basePos = g.main.rectTransform.anchoredPosition;
            Vector2 off = on ? new Vector2(Random.Range(-7f, 7f), Random.Range(-2f, 2f)) : new Vector2(2.5f, -1.5f);
            g.ghost.rectTransform.anchoredPosition = basePos + off;
        }
    }

    // ------------------------------------------------------------------ helpers

    private float MusicTarget() => (director != null ? director.MusicVolume : 0.8f) * GameAudioSettings.Music * GameAudioSettings.Master;

    private IEnumerator FadeMusic(float to, float seconds)
    {
        if (music == null) yield break;
        float from = music.volume;
        for (float t = 0f; t < seconds && !leaving; t += Time.unscaledDeltaTime)
        {
            music.volume = Mathf.Lerp(from, to, t / seconds);
            yield return null;
        }
        if (!leaving) music.volume = to;
    }

    private IEnumerator WaitUnscaled(float seconds)
    {
        float end = Time.unscaledTime + seconds;
        while (Time.unscaledTime < end && !skip) yield return null;
    }

    private static RawImage Raw(string name, Transform parent, Texture tex, Color color)
    {
        RawImage raw = HoloPanel.NewRect(name, parent).gameObject.AddComponent<RawImage>();
        HoloPanel.Stretch(raw.rectTransform, 0f);
        raw.texture = tex;
        raw.color = color;
        raw.raycastTarget = false;
        return raw;
    }

    private static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
    private static float EaseOutCubic(float t) { t = Mathf.Clamp01(t); float u = 1f - t; return 1f - u * u * u; }
    private static float EaseOutBack(float t)
    {
        t = Mathf.Clamp01(t);
        const float c1 = 1.70158f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
    }

    // ------------------------------------------------------------------ generated art (made once, kept for the session)

    private static Texture2D starFarTex, starNearTex, nebulaTex, vignetteTex, scanTex;
    private static Sprite planetSprite;

    private static Texture2D StarTexture(ref Texture2D cache, int w, int h, int count, int seed)
    {
        if (cache != null) return cache;
        Color32[] px = new Color32[w * h];
        System.Random rng = new System.Random(seed);
        for (int i = 0; i < count; i++)
        {
            int x = rng.Next(w), y = rng.Next(h);
            float b = (float)System.Math.Pow(rng.NextDouble(), 2.2) * 0.85f + 0.15f;
            bool warm = rng.NextDouble() < 0.3;
            Color32 c = warm
                ? new Color32(255, (byte)(170 + rng.Next(60)), (byte)(110 + rng.Next(60)), (byte)(255 * b))
                : new Color32(255, 255, 255, (byte)(255 * b));
            px[y * w + x] = c;
            if (b > 0.8f) // a few bigger stars
            {
                byte a = (byte)(c.a / 3);
                px[y * w + (x + 1) % w] = new Color32(c.r, c.g, c.b, a);
                px[((y + 1) % h) * w + x] = new Color32(c.r, c.g, c.b, a);
            }
        }
        cache = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        cache.SetPixels32(px);
        cache.Apply();
        return cache;
    }

    // Dark violet / rust nebula like the game's sky.
    private static Texture2D NebulaTexture()
    {
        if (nebulaTex != null) return nebulaTex;
        const int w = 256, h = 160;
        Color32[] px = new Color32[w * h];
        Color deep = new Color(0.16f, 0.04f, 0.14f), rust = new Color(0.62f, 0.22f, 0.09f), glow = new Color(1f, 0.62f, 0.32f);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float u = x / (float)w * 3f, v = y / (float)h * 2f;
            float n = 0f, amp = 0.5f, f = 1f;
            for (int o = 0; o < 5; o++) { n += Mathf.PerlinNoise(u * f + 13.1f, v * f + 7.7f) * amp; amp *= 0.5f; f *= 2f; }
            // a soft diagonal "galaxy band"
            float band = Mathf.Exp(-Mathf.Pow((v - u * 0.35f - 0.4f) * 1.6f, 2f));
            float k = Mathf.Clamp01(n * 1.1f * (0.45f + band * 0.8f));
            Color c = k < 0.55f ? Color.Lerp(deep, rust, k / 0.55f) : Color.Lerp(rust, glow, (k - 0.55f) / 0.45f);
            float a = Mathf.Clamp01((k - 0.25f) / 0.6f) * 0.85f;
            px[y * w + x] = new Color(c.r, c.g, c.b, a);
        }
        nebulaTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        nebulaTex.SetPixels32(px);
        nebulaTex.Apply();
        return nebulaTex;
    }

    // The planet we just left: dark disc, sunlit orange rim and atmosphere on top.
    private static Sprite PlanetSprite()
    {
        if (planetSprite != null) return planetSprite;
        const int size = 512;
        Color32[] px = new Color32[size * size];
        const float r = 0.86f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float light = Mathf.Clamp01((d > 0.0001f ? dy / d : 0f) * 0.9f + 0.25f);
            Color c;
            if (d <= r)
            {
                float rim = Mathf.Pow(Mathf.Clamp01((d - r * 0.9f) / (r * 0.1f)), 2f) * light;
                float bands = 0.5f + 0.5f * Mathf.PerlinNoise(dx * 6f + 3f, dy * 18f);
                Color baseCol = Color.Lerp(new Color(0.035f, 0.02f, 0.02f), new Color(0.09f, 0.045f, 0.03f), bands);
                c = Color.Lerp(baseCol, new Color(1f, 0.5f, 0.12f), rim * 0.9f);
                c.a = 1f;
            }
            else
            {
                float atmo = Mathf.Exp(-(d - r) * 30f) * light;
                c = new Color(1f, 0.45f, 0.1f, Mathf.Clamp01(atmo * 0.8f));
            }
            px[y * size + x] = c;
        }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        tex.SetPixels32(px);
        tex.Apply();
        planetSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return planetSprite;
    }

    private static Texture2D VignetteTexture()
    {
        if (vignetteTex != null) return vignetteTex;
        const int size = 256;
        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
            float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.414f;
            float a = Mathf.Clamp01((d - 0.35f) / 0.65f);
            px[y * size + x] = new Color(0f, 0f, 0f, a * a * 0.9f);
        }
        vignetteTex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        vignetteTex.SetPixels32(px);
        vignetteTex.Apply();
        return vignetteTex;
    }

    private static Texture2D ScanTexture()
    {
        if (scanTex != null) return scanTex;
        scanTex = new Texture2D(1, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
        scanTex.SetPixels32(new[] { new Color32(255, 255, 255, 0), new Color32(255, 255, 255, 0), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 90) });
        scanTex.Apply();
        return scanTex;
    }
}
