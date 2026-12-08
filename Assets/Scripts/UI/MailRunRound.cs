using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Cyverse.Audio;

namespace Cyverse.UI
{
    /// <summary>
    /// PHISH FRENZY illustrates phishing delivery and an unexpected MFA approval,
    /// played as a fixed-shooter arcade game. The player's lure launcher sits at
    /// the bottom; waves of inboxes swoop in, settle into a drifting formation
    /// and peel off to dive. Green inboxes belong to users who click links (the
    /// targets); grey inboxes belong to users who report phishing (hitting one
    /// is a report). A spam filter sweeps the screen and eats lures, and alerts
    /// fall from careful users. Three waves, then the phone shows the stolen
    /// password plus an approved sign-in, and a security key blocking it.
    /// </summary>
    public sealed class MailRunRound : ArcadeRound
    {
        public const int StrikesAllowed = 3;
        public const int LivesAtStart = 3;
        public const float RoundSeconds = 90f;
        private const int WinTickets = 20;
        private const int ConsolationTickets = 5;
        private const int TicketsPerHit = 2;

        // Cabinet coordinates (centre origin, inside the cabinet box).
        private const float CabWidth = 620f, CabHeight = 430f;
        private const float FilterY = 0f, LauncherY = -178f;
        private const float SlotSpacing = 74f, InboxWidth = 64f, InboxHeight = 42f;
        private static readonly float[] RowY = { 158f, 110f, 62f };
        private const int Cols = 7;
        private const float MinX = -270f, MaxX = 270f;
        private const float LauncherSpeed = 360f, LauncherAccel = 2600f;
        private const float LureSpeed = 600f, SendCooldown = 0.26f;
        private const float AlertSpeed = 190f;
        private const float FilterWidth = 140f;
        private const float EnterSeconds = 1.25f, ReturnSeconds = 0.9f;

        /// <summary>One wave: its formation (top row first; G = clicks links,
        /// R = reports phishing, . = empty), how often inboxes dive, how often
        /// alerts fall, whether the spam filter is up, and the one-line lesson
        /// shown as the wave starts.</summary>
        private sealed class Wave
        {
            public string[] rows;
            public float diveEvery, alertEvery, diveSpeed;
            public int maxDivers;
            public bool filter;
            public string intro;
        }

        private static readonly Wave[] Waves =
        {
            new Wave
            {
                rows = new[] { "G.R.R.G", "...G..." },
                diveEvery = 4f, diveSpeed = 180f, maxDivers = 1, alertEvery = 0f, filter = false,
                intro = "<b>WAVE 1</b>  Hit the <color=#4CE087><b>green inboxes</b></color>: these users click links without checking. " +
                        "Grey inboxes <b>report phishing</b>, so don't hit those.",
            },
            new Wave
            {
                rows = new[] { "R.G.G.R", ".RG.GR." },
                diveEvery = 2.6f, diveSpeed = 220f, maxDivers = 2, alertEvery = 2.4f, filter = true,
                intro = "<b>WAVE 2</b>  A <color=#FF8A7A><b>spam filter</b></color> now sweeps the screen and blocks lures. " +
                        "Careful users send <b>alerts</b>: dodge them.",
            },
            new Wave
            {
                rows = new[] { "G.R.R.G", "..G.G..", ".R.G.R." },
                diveEvery = 1.8f, diveSpeed = 250f, maxDivers = 3, alertEvery = 1.4f, filter = true,
                intro = "<b>WAVE 3</b>  The security team is on alert. Land the last lures before they trace you.",
            },
        };

        /// <summary>Green inboxes across all waves: land every one to win.</summary>
        public static readonly int HitsToWin = CountGreens();

        private static int CountGreens()
        {
            int n = 0;
            foreach (Wave w in Waves)
                foreach (string row in w.rows)
                    foreach (char c in row) if (c == 'G') n++;
            return n;
        }

        private enum InboxState { Hidden, Enter, Formation, Dive, Return, Exit, Popping }

        private sealed class Inbox
        {
            public RectTransform rt;
            public Image body;
            public TMP_Text label;
            public Outline edge;
            public int row, col;
            public bool green;
            public InboxState state;
            public float t, delay, flash;
            public Vector2 pos, from, control;
            public float diveTargetX, diveSpeed;
        }

        private sealed class Shot
        {
            public RectTransform rt;
            public bool live;
            public Vector2 velocity;
            public float life;
        }

        private enum Step { Play, Clearing, Phone }

        private Inbox[] inboxes;
        private readonly Shot[] lures = new Shot[3];
        private readonly Shot[] alerts = new Shot[6];
        private readonly Shot[] sparks = new Shot[18];
        private readonly RectTransform[] rain = new RectTransform[26];
        private readonly float[] rainSpeed = new float[26];
        private TMP_Text[] popups;
        private float[] popupLife;
        private RectTransform cab, launcher, filter;
        private CanvasGroup launcherGroup;
        private TMP_Text banner;
        private float bannerLeft;
        private float launcherX, launcherVel, cooldown;
        private float filterX, filterDir = 1f;
        private float timeLeft, stateTime, launcherKick, formTime, clearLeft;
        private float diveTimer, alertTimer, invulnerable;
        private int hits, strikes, lives, wave;
        private bool hazardsPaused, aimForTest;
        private Step step;

        private RectTransform phone;
        private Image phoneScreen, approveButton;
        private TMP_Text phoneText, phoneCaption, approveLabel;
        private int phoneStage;

        protected override string MachineName => "PHISH FRENZY";
        protected override string Tagline =>
            "Fire lures at the <color=#4CE087><b>green inboxes</b></color>: those users click links without checking.\n" +
            "Don't hit grey inboxes (they report phishing). Dodge diving inboxes and falling alerts. Three waves.";
        protected override string PlayKeys => "← / → MOVE     ·     SPACE FIRE";
        protected override Color Accent => new Color(0.22f, 0.82f, 1f);

        /// <summary>Test views.</summary>
        public int Hits => hits;
        public int Strikes => strikes;
        public int Lives => lives;
        public int WaveNumber => wave + 1;

        // ---- Build ------------------------------------------------------------------

        protected override void BuildPlayfield(RectTransform field)
        {
            cab = Box(field, "Cabinet", new Color(0.035f, 0.05f, 0.10f, 1f), new Vector2(-142f, 0f),
                new Vector2(CabWidth, CabHeight));
            // Inboxes fly in from off screen, so clip them to the screen.
            cab.gameObject.AddComponent<RectMask2D>();

            // Data rain: faint packets drifting down give the screen its motion.
            for (int i = 0; i < rain.Length; i++)
            {
                float size = Random.Range(2f, 4f);
                rain[i] = Box(cab, "Rain" + i, new Color(0.22f, 0.82f, 1f, Random.Range(0.10f, 0.28f)),
                    new Vector2(Random.Range(-CabWidth * 0.5f, CabWidth * 0.5f), Random.Range(-CabHeight * 0.5f, CabHeight * 0.5f)),
                    new Vector2(size, size * Random.Range(1.5f, 4f)));
                rainSpeed[i] = Random.Range(30f, 90f);
            }
            Box(cab, "Track", new Color(0.20f, 0.26f, 0.34f, 1f), new Vector2(0f, LauncherY - 24f), new Vector2(CabWidth - 30f, 3f));

            BuildInboxes();

            filter = Box(cab, "SpamFilter", new Color(1f, 0.42f, 0.36f, 0.85f), new Vector2(0f, FilterY), new Vector2(FilterWidth, 16f));
            Box(filter, "Glow", new Color(1f, 0.42f, 0.36f, 0.18f), Vector2.zero, new Vector2(FilterWidth + 26f, 40f)).SetAsFirstSibling();
            TMP_Text filterLabel = Label(filter, "Label", "<b>SPAM FILTER</b>", 12f, new Color(0.12f, 0.02f, 0.02f));
            filterLabel.characterSpacing = 2f;
            filterLabel.enableWordWrapping = false;
            filter.gameObject.SetActive(false);

            BuildLauncher();

            for (int i = 0; i < lures.Length; i++)
            {
                RectTransform env = Box(cab, "Email" + i, new Color(0.96f, 0.96f, 0.90f, 1f), Vector2.zero, new Vector2(24f, 16f));
                // A flap drawn as two tilted strips.
                RectTransform l = Box(env, "FlapL", new Color(0.55f, 0.58f, 0.62f, 1f), new Vector2(-6f, 2f), new Vector2(14f, 2f));
                l.localRotation = Quaternion.Euler(0f, 0f, -32f);
                RectTransform r = Box(env, "FlapR", new Color(0.55f, 0.58f, 0.62f, 1f), new Vector2(6f, 2f), new Vector2(14f, 2f));
                r.localRotation = Quaternion.Euler(0f, 0f, 32f);
                Box(env, "Trail", new Color(0.22f, 0.82f, 1f, 0.35f), new Vector2(0f, -16f), new Vector2(4f, 16f));
                env.gameObject.SetActive(false);
                lures[i] = new Shot { rt = env };
            }

            for (int i = 0; i < alerts.Length; i++)
            {
                RectTransform a = Box(cab, "Alert" + i, new Color(1f, 0.55f, 0.40f, 1f), Vector2.zero, new Vector2(18f, 18f));
                a.localRotation = Quaternion.Euler(0f, 0f, 45f);
                Box(a, "Core", new Color(1f, 0.85f, 0.55f, 1f), Vector2.zero, new Vector2(8f, 8f));
                a.gameObject.SetActive(false);
                alerts[i] = new Shot { rt = a };
            }

            for (int i = 0; i < sparks.Length; i++)
            {
                RectTransform sp = Box(cab, "Spark" + i, Color.white, Vector2.zero, new Vector2(6f, 6f));
                sp.gameObject.SetActive(false);
                sparks[i] = new Shot { rt = sp };
            }

            popups = new TMP_Text[4];
            popupLife = new float[popups.Length];
            for (int i = 0; i < popups.Length; i++)
            {
                popups[i] = Label(cab, "Popup" + i, string.Empty, 18f, Color.white);
                RectTransform prt = popups[i].rectTransform;
                prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
                prt.sizeDelta = new Vector2(180f, 30f);
                popups[i].enableWordWrapping = false;
            }

            banner = Label(cab, "WaveBanner", string.Empty, 40f, Accent);
            RectTransform brt = banner.rectTransform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0.5f);
            brt.sizeDelta = new Vector2(CabWidth, 60f);
            brt.anchoredPosition = new Vector2(0f, -60f);
            banner.characterSpacing = 10f;
            banner.enableWordWrapping = false;

            BuildPhone(field);
            launcherX = 0f;
            filterX = -200f;
            wave = 0;
            AssignWave(0, true);
            Layout();
        }

        private void BuildInboxes()
        {
            inboxes = new Inbox[RowY.Length * Cols];
            for (int row = 0; row < RowY.Length; row++)
                for (int col = 0; col < Cols; col++)
                {
                    var box = new Inbox { row = row, col = col };
                    box.rt = Box(cab, $"Inbox_{row}_{col}", Color.gray, Vector2.zero, new Vector2(InboxWidth, InboxHeight));
                    box.body = box.rt.GetComponent<Image>();
                    // An inbox tray: a dark slot along the bottom.
                    Box(box.rt, "Slot", new Color(0f, 0f, 0f, 0.5f), new Vector2(0f, -15f), new Vector2(InboxWidth - 22f, 5f));
                    box.label = Label(box.rt, "Name", string.Empty, 12f, Color.white);
                    box.label.rectTransform.offsetMin = new Vector2(3f, 8f);
                    box.label.rectTransform.offsetMax = new Vector2(-3f, -3f);
                    box.edge = box.rt.gameObject.AddComponent<Outline>();
                    box.edge.effectDistance = new Vector2(2f, 2f);
                    box.rt.gameObject.SetActive(false);
                    inboxes[row * Cols + col] = box;
                }
        }

        private void BuildLauncher()
        {
            launcher = Box(cab, "Launcher", new Color(0.22f, 0.82f, 1f, 1f), new Vector2(0f, LauncherY), new Vector2(40f, 18f));
            launcherGroup = launcher.gameObject.AddComponent<CanvasGroup>();
            Box(launcher, "Nozzle", new Color(0.70f, 0.95f, 1f, 1f), new Vector2(0f, 15f), new Vector2(12f, 14f));
            RectTransform wl = Box(launcher, "WingL", new Color(0.12f, 0.52f, 0.70f, 1f), new Vector2(-24f, -4f), new Vector2(26f, 8f));
            wl.localRotation = Quaternion.Euler(0f, 0f, -22f);
            RectTransform wr = Box(launcher, "WingR", new Color(0.12f, 0.52f, 0.70f, 1f), new Vector2(24f, -4f), new Vector2(26f, 8f));
            wr.localRotation = Quaternion.Euler(0f, 0f, 22f);
            Box(launcher, "Window", new Color(0.04f, 0.10f, 0.16f, 1f), new Vector2(0f, 2f), new Vector2(14f, 7f));
            Box(launcher, "Glow", new Color(1f, 0.78f, 0.40f, 0.65f), new Vector2(0f, -13f), new Vector2(16f, 5f));
        }

        /// <summary>Gives the pooled inboxes this wave's roles. Instant places
        /// them straight in formation (first build and tests).</summary>
        private void AssignWave(int index, bool instant)
        {
            Wave w = Waves[index];
            int order = 0;
            foreach (Inbox box in inboxes)
            {
                string row = box.row < w.rows.Length ? w.rows[box.row] : string.Empty;
                char c = box.col < row.Length ? row[box.col] : '.';
                if (c != 'G' && c != 'R')
                {
                    box.state = InboxState.Hidden;
                    box.rt.gameObject.SetActive(false);
                    continue;
                }
                box.green = c == 'G';
                box.flash = 0f;
                box.rt.localScale = Vector3.one;
                box.rt.gameObject.SetActive(true);
                box.body.color = BaseColor(box);
                box.label.text = box.green ? "<b>CLICKS\nLINKS</b>" : "REPORTS\nPHISH";
                box.label.color = box.green ? Color.white : new Color(0.78f, 0.84f, 0.90f);
                box.edge.effectColor = box.green ? new Color(0.30f, 0.95f, 0.55f, 0.9f) : new Color(0.55f, 0.62f, 0.70f, 0.5f);
                if (instant)
                {
                    box.state = InboxState.Formation;
                    box.pos = SlotPos(box);
                }
                else
                {
                    // Swoop in from a top corner, alternating sides, through a
                    // low point near the middle, then up into the slot.
                    float side = order % 2 == 0 ? -1f : 1f;
                    box.state = InboxState.Enter;
                    box.t = 0f;
                    box.delay = order * 0.08f;
                    box.from = new Vector2(side * (CabWidth * 0.5f + 60f), CabHeight * 0.5f + 40f);
                    box.control = new Vector2(-side * 60f, -110f + box.row * 20f);
                    box.pos = box.from;
                }
                order++;
            }
        }

        private static Color BaseColor(Inbox box) => box.green
            ? new Color(0.12f, 0.55f, 0.30f, 1f)
            : new Color(0.22f, 0.26f, 0.32f, 1f);

        private Vector2 SlotPos(Inbox box)
        {
            float sway = hazardsPaused ? 0f : Mathf.Sin(formTime * 0.8f) * 36f;
            float bob = Bob(formTime, box.col, hazardsPaused);
            return new Vector2((box.col - (Cols - 1) * 0.5f) * SlotSpacing + sway, RowY[box.row] + bob);
        }

        /// <summary>The formation's small up-and-down wave. It is decoration
        /// only (the sway is the part that matters for aiming), so Reduce
        /// Motion stills it. Public for tests.</summary>
        public static float Bob(float formTime, int col, bool paused) =>
            paused || Cyverse.Settings.AccessibilitySettings.ReduceMotion
                ? 0f : Mathf.Sin(formTime * 1.7f + col * 0.6f) * 3f;

        private void BuildPhone(RectTransform field)
        {
            RectTransform side = Box(field, "PhoneSide", new Color(0.03f, 0.05f, 0.08f, 1f), new Vector2(318f, 0f), new Vector2(276f, CabHeight));
            TMP_Text heading = Label(side, "Heading", "<b>TARGET USER'S PHONE</b>", 16f, Dim);
            heading.rectTransform.anchorMin = new Vector2(0f, 1f);
            heading.rectTransform.anchorMax = new Vector2(1f, 1f);
            heading.rectTransform.pivot = new Vector2(0.5f, 1f);
            heading.rectTransform.sizeDelta = new Vector2(0f, 30f);
            heading.rectTransform.anchoredPosition = new Vector2(0f, -10f);
            heading.characterSpacing = 3f;

            phone = Box(side, "Phone", new Color(0.14f, 0.15f, 0.18f, 1f), new Vector2(0f, 26f), new Vector2(150f, 260f));
            phoneScreen = Box(phone, "Screen", new Color(0.05f, 0.08f, 0.12f, 1f), new Vector2(0f, 4f), new Vector2(134f, 226f)).GetComponent<Image>();
            Box(phone, "Speaker", new Color(0.05f, 0.05f, 0.06f, 1f), new Vector2(0f, 121f), new Vector2(34f, 4f));
            phoneText = Label(phoneScreen.transform, "Text", string.Empty, 15f, Ink);
            phoneText.rectTransform.offsetMin = new Vector2(8f, 56f);
            phoneText.rectTransform.offsetMax = new Vector2(-8f, -10f);

            approveButton = Box(phoneScreen.transform, "Approve", new Color(0.20f, 0.60f, 0.95f, 1f), new Vector2(0f, -78f), new Vector2(104f, 34f)).GetComponent<Image>();
            approveLabel = Label(approveButton.transform, "Label", "<b>APPROVE</b>", 14f, Color.white);
            approveButton.gameObject.SetActive(false);

            phoneCaption = Label(side, "Caption", string.Empty, 15f, Ink);
            phoneCaption.rectTransform.anchorMin = new Vector2(0f, 0f);
            phoneCaption.rectTransform.anchorMax = new Vector2(1f, 0f);
            phoneCaption.rectTransform.pivot = new Vector2(0.5f, 0f);
            phoneCaption.rectTransform.sizeDelta = new Vector2(-24f, 76f);
            phoneCaption.rectTransform.anchoredPosition = new Vector2(0f, 8f);
            RefreshPhone();
        }

        // ---- Play -------------------------------------------------------------------

        protected override void BeginPlay()
        {
            hits = 0;
            strikes = 0;
            lives = LivesAtStart;
            timeLeft = RoundSeconds;
            filterX = -200f;
            cooldown = 0.25f;
            invulnerable = 0f;
            formTime = 0f;
            StartWave(0);
            RefreshStatus();
            RefreshPhone();
        }

        private void StartWave(int index)
        {
            wave = index;
            step = Step.Play;
            Wave w = Waves[index];
            ClearProjectiles();
            AssignWave(index, hazardsPaused);
            filter.gameObject.SetActive(w.filter && !hazardsPaused);
            diveTimer = w.diveEvery > 0f ? w.diveEvery + 1.5f : 0f;
            alertTimer = w.alertEvery > 0f ? w.alertEvery + 1.5f : 0f;
            banner.text = $"<b>WAVE {index + 1}</b>";
            bannerLeft = 1.6f;
            Flash(w.intro, 5f);
            if (index > 0 && Sfx.Instance != null) Sfx.Instance.PlayConfirm();
        }

        protected override void TickPlay(float dt)
        {
            dt = Mathf.Min(dt, 0.05f);
            stateTime += dt;
            StepRain(dt);
            StepSparks(dt);
            StepBanner(dt);
            if (step == Step.Phone) { TickPhone(); StepInboxes(dt); Layout(); return; }

            timeLeft -= dt;
            if (!hazardsPaused) formTime += dt;
            Wave w = Waves[wave];

            if (filter.gameObject.activeSelf && !hazardsPaused)
            {
                float speed = Mathf.Lerp(140f, 230f, wave / 2f);
                filterX += filterDir * speed * dt;
                float edge = MaxX - FilterWidth * 0.5f + 30f;
                if (filterX > edge) { filterX = edge; filterDir = -1f; }
                if (filterX < -edge) { filterX = -edge; filterDir = 1f; }
            }

            float input = 0f;
            if (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A)) input -= 1f;
            if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D)) input += 1f;
            launcherVel = Mathf.MoveTowards(launcherVel, input * LauncherSpeed, LauncherAccel * dt);
            float x = launcherX + launcherVel * dt;
            launcherX = Mathf.Clamp(x, MinX, MaxX);
            if (!Mathf.Approximately(x, launcherX)) launcherVel = 0f;

            cooldown -= dt;
            if (step == Step.Play && Input.GetKeyDown(KeyCode.Space)) Send();

            if (step == Step.Play && !hazardsPaused)
            {
                if (w.diveEvery > 0f && (diveTimer -= dt) <= 0f)
                {
                    diveTimer = w.diveEvery * Random.Range(0.8f, 1.2f);
                    StartDive(w);
                }
                if (w.alertEvery > 0f && (alertTimer -= dt) <= 0f)
                {
                    alertTimer = w.alertEvery * Random.Range(0.8f, 1.2f);
                    DropAlert();
                }
            }

            StepLures(dt);
            StepAlerts(dt);
            StepInboxes(dt);
            if (Phase != State.Playing) return;
            CheckLauncherHits();
            if (Phase != State.Playing) return;

            invulnerable = Mathf.Max(0f, invulnerable - dt);
            launcherGroup.alpha = invulnerable > 0f ? (Mathf.Repeat(invulnerable * 8f, 1f) < 0.5f ? 0.25f : 1f) : 1f;
            launcherKick = Mathf.MoveTowards(launcherKick, 0f, dt * 5f);

            if (step == Step.Clearing && (clearLeft -= dt) <= 0f)
                StartWave(wave + 1);

            RefreshStatus();
            Layout();

            if (timeLeft <= 0f)
                Lose("TIME'S UP", $"{hits} of {HitsToWin} lures reached users who click links.\n" +
                    "Reporting suspicious messages and filtering email can stop phishing attempts.");
        }

        private bool Send()
        {
            if (cooldown > 0f) return false;
            foreach (Shot lure in lures)
            {
                if (lure.live) continue;
                lure.live = true;
                lure.rt.gameObject.SetActive(true);
                lure.rt.anchoredPosition = new Vector2(launcherX, LauncherY + 24f);
                lure.rt.localRotation = Quaternion.identity;
                cooldown = SendCooldown;
                launcherKick = 1f;
                if (Sfx.Instance != null) Sfx.Instance.PlayArcadeShot();
                return true;
            }
            return false;
        }

        private void StepLures(float dt)
        {
            foreach (Shot lure in lures)
            {
                if (!lure.live) continue;
                Vector2 p = lure.rt.anchoredPosition;
                float before = p.y;
                p.y += LureSpeed * dt;
                lure.rt.anchoredPosition = p;
                lure.rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(p.y * 0.05f) * 6f);

                if (filter.gameObject.activeSelf && before < FilterY && p.y >= FilterY - 8f &&
                    Mathf.Abs(p.x - filterX) < FilterWidth * 0.5f + 10f)
                {
                    Kill(lure);
                    Burst(new Vector2(p.x, FilterY), UiTheme.Wrong, 4);
                    Popup(new Vector2(p.x, FilterY + 26f), UiTheme.OutcomeText("<b>FILTERED</b>", false));
                    if (Sfx.Instance != null) Sfx.Instance.PlayClick();
                    continue;
                }

                Inbox hit = null;
                float best = float.MaxValue;
                foreach (Inbox box in inboxes)
                {
                    if (!Hittable(box)) continue;
                    if (Mathf.Abs(box.pos.x - p.x) < InboxWidth * 0.5f + 8f &&
                        Mathf.Abs(box.pos.y - p.y) < InboxHeight * 0.5f + 8f &&
                        box.pos.y < best)
                    {
                        hit = box;
                        best = box.pos.y;
                    }
                }
                if (hit != null) { Kill(lure); Land(hit); }
                else if (p.y > CabHeight * 0.5f + 20f) Kill(lure);
            }
        }

        private static bool Hittable(Inbox box) =>
            box.state == InboxState.Formation || box.state == InboxState.Dive ||
            box.state == InboxState.Return || (box.state == InboxState.Enter && box.t > box.delay);

        private void Land(Inbox box)
        {
            if (box.green)
            {
                hits++;
                box.state = InboxState.Popping;
                box.t = 0f;
                Burst(box.pos, UiTheme.Correct, 8);
                Popup(box.pos + new Vector2(0f, 30f), UiTheme.OutcomeText("<b>CLICKED!</b>", true));
                if (Sfx.Instance != null) Sfx.Instance.PlayArcadePop();
                RefreshPhone();
                if (hits >= HitsToWin) { StartPhone(); return; }
                if (!AnyGreenLeft()) ClearWave();
            }
            else
            {
                strikes++;
                box.flash = 1f;
                Burst(box.pos, UiTheme.Wrong, 5);
                Popup(box.pos + new Vector2(0f, 30f), UiTheme.OutcomeText("<b>REPORTED!</b>", false));
                if (Sfx.Instance != null) Sfx.Instance.PlayDeny();
                Flash(UiTheme.OutcomeText("<b>This user reported the lure.</b>", false) +
                    " Reports alert the security team.", 2.4f);
                if (strikes >= StrikesAllowed)
                    Lose("REPORTED", "Three users reported the suspicious message.\n" +
                        "Reports help the security team spot and block a phishing campaign.");
            }
            RefreshStatus();
        }

        private bool AnyGreenLeft()
        {
            foreach (Inbox box in inboxes)
                if (box.green && box.state != InboxState.Hidden && box.state != InboxState.Popping) return true;
            return false;
        }

        /// <summary>Every green inbox in this wave was hit: the rest fly off
        /// and the next wave comes in.</summary>
        private void ClearWave()
        {
            step = Step.Clearing;
            clearLeft = hazardsPaused ? 0.15f : 1.4f;
            foreach (Inbox box in inboxes)
                if (box.state != InboxState.Hidden && box.state != InboxState.Popping)
                {
                    box.state = InboxState.Exit;
                    box.t = 0f;
                }
            foreach (Shot a in alerts) Kill(a);
            Flash(UiTheme.OutcomeText($"<b>Wave {wave + 1} clear!</b>", true), 1.6f);
        }

        private void StartDive(Wave w)
        {
            int diving = 0;
            foreach (Inbox box in inboxes)
                if (box.state == InboxState.Dive) diving++;
            if (diving >= w.maxDivers) return;

            // Mostly careful users dive at the launcher; now and then a green
            // one does, which is a chance for a quick shot.
            bool wantGreen = Random.value < 0.25f;
            Inbox pick = PickFormation(wantGreen) ?? PickFormation(!wantGreen);
            if (pick == null) return;
            pick.state = InboxState.Dive;
            pick.t = 0f;
            pick.from = pick.pos;
            pick.diveTargetX = launcherX;
            pick.diveSpeed = w.diveSpeed;
        }

        private Inbox PickFormation(bool green)
        {
            int count = 0;
            foreach (Inbox box in inboxes)
                if (box.state == InboxState.Formation && box.green == green) count++;
            if (count == 0) return null;
            int n = Random.Range(0, count);
            foreach (Inbox box in inboxes)
                if (box.state == InboxState.Formation && box.green == green && n-- == 0) return box;
            return null;
        }

        private void DropAlert()
        {
            Inbox from = PickFormation(false);
            if (from == null) return;
            foreach (Shot a in alerts)
            {
                if (a.live) continue;
                a.live = true;
                a.rt.gameObject.SetActive(true);
                a.rt.anchoredPosition = from.pos + new Vector2(0f, -InboxHeight * 0.5f);
                // Aimed loosely at the launcher, never sideways enough to be unfair.
                float dx = Mathf.Clamp((launcherX - from.pos.x) * 0.35f, -90f, 90f);
                a.velocity = new Vector2(dx, -AlertSpeed);
                from.flash = 0.6f;
                return;
            }
        }

        private void StepAlerts(float dt)
        {
            foreach (Shot a in alerts)
            {
                if (!a.live) continue;
                Vector2 p = a.rt.anchoredPosition + a.velocity * dt;
                a.rt.anchoredPosition = p;
                a.rt.localRotation = Quaternion.Euler(0f, 0f, 45f + stateTime * 180f);
                if (p.y < -CabHeight * 0.5f - 20f) Kill(a);
            }
        }

        private void StepInboxes(float dt)
        {
            foreach (Inbox box in inboxes)
            {
                switch (box.state)
                {
                    case InboxState.Hidden:
                        continue;
                    case InboxState.Enter:
                    {
                        box.t += dt;
                        float k = Mathf.Clamp01((box.t - box.delay) / EnterSeconds);
                        float e = k * k * (3f - 2f * k);
                        Vector2 target = SlotPos(box);
                        Vector2 a = Vector2.Lerp(box.from, box.control, e);
                        Vector2 b = Vector2.Lerp(box.control, target, e);
                        box.pos = Vector2.Lerp(a, b, e);
                        if (k >= 1f) box.state = InboxState.Formation;
                        break;
                    }
                    case InboxState.Formation:
                        box.pos = SlotPos(box);
                        break;
                    case InboxState.Dive:
                    {
                        box.t += dt;
                        // A short hop up, then a weaving dive that drifts
                        // toward where the launcher was.
                        float hop = Mathf.Sin(Mathf.Clamp01(box.t / 0.35f) * Mathf.PI) * 18f;
                        float down = Mathf.Max(0f, box.t - 0.2f) * box.diveSpeed;
                        float drift = Mathf.Clamp01(box.t / 1.4f);
                        float x = Mathf.Lerp(box.from.x, box.diveTargetX, drift) + Mathf.Sin(box.t * 3.6f) * 46f;
                        box.pos = new Vector2(Mathf.Clamp(x, -CabWidth * 0.5f + 30f, CabWidth * 0.5f - 30f), box.from.y + hop - down);
                        if (box.pos.y < -CabHeight * 0.5f - 40f)
                        {
                            box.state = InboxState.Return;
                            box.t = 0f;
                            box.from = new Vector2(SlotPos(box).x, CabHeight * 0.5f + 40f);
                        }
                        break;
                    }
                    case InboxState.Return:
                    {
                        box.t += dt;
                        float k = Mathf.Clamp01(box.t / ReturnSeconds);
                        box.pos = Vector2.Lerp(box.from, SlotPos(box), k * k * (3f - 2f * k));
                        if (k >= 1f) box.state = InboxState.Formation;
                        break;
                    }
                    case InboxState.Exit:
                        box.t += dt;
                        box.pos += new Vector2(0f, (120f + box.t * 500f) * dt);
                        if (box.pos.y > CabHeight * 0.5f + 60f) Hide(box);
                        break;
                    case InboxState.Popping:
                    {
                        box.t += dt;
                        float k = Mathf.Clamp01(box.t / 0.25f);
                        box.rt.localScale = Vector3.one * (1f + k * 0.4f);
                        box.body.color = Color.Lerp(UiTheme.Correct, new Color(1f, 1f, 1f, 0f), k);
                        if (k >= 1f) Hide(box);
                        break;
                    }
                }
                if (box.state == InboxState.Hidden || box.state == InboxState.Popping) continue;
                box.flash = Mathf.MoveTowards(box.flash, 0f, dt * 1.6f);
                box.body.color = Color.Lerp(BaseColor(box), UiTheme.Wrong, box.flash);
            }
        }

        private void Hide(Inbox box)
        {
            box.state = InboxState.Hidden;
            box.rt.localScale = Vector3.one;
            box.rt.gameObject.SetActive(false);
        }

        /// <summary>A diving inbox or a falling alert reached the launcher.</summary>
        private void CheckLauncherHits()
        {
            if (invulnerable > 0f || step != Step.Play) return;
            foreach (Shot a in alerts)
            {
                if (!a.live) continue;
                Vector2 p = a.rt.anchoredPosition;
                if (Mathf.Abs(p.x - launcherX) < 30f && Mathf.Abs(p.y - LauncherY) < 18f)
                {
                    Kill(a);
                    LoseLife("<b>An alert reached you.</b> The security team is tracing the sender.");
                    return;
                }
            }
            foreach (Inbox box in inboxes)
            {
                if (box.state != InboxState.Dive) continue;
                if (Mathf.Abs(box.pos.x - launcherX) < InboxWidth * 0.5f + 20f &&
                    Mathf.Abs(box.pos.y - LauncherY) < InboxHeight * 0.5f + 10f)
                {
                    box.state = InboxState.Return;
                    box.t = 0f;
                    box.from = new Vector2(SlotPos(box).x, CabHeight * 0.5f + 40f);
                    box.pos = box.from;
                    LoseLife("<b>A user spotted you.</b> Their report alerts the security team.");
                    return;
                }
            }
        }

        private void LoseLife(string why)
        {
            lives--;
            invulnerable = 1.6f;
            Burst(new Vector2(launcherX, LauncherY), UiTheme.Wrong, 10);
            UiMotion.Shake(cab, 6f);
            if (Sfx.Instance != null) Sfx.Instance.PlayDeny();
            foreach (Shot a in alerts) Kill(a);
            Flash(UiTheme.OutcomeText(why, false), 2.4f);
            if (lives <= 0)
                Lose("TRACED", "Alerts and careful users led the security team to your sender.\n" +
                    "Fast reports and security alerts shut down phishing campaigns.");
        }

        private void Kill(Shot shot)
        {
            shot.live = false;
            shot.rt.gameObject.SetActive(false);
        }

        private void ClearProjectiles()
        {
            foreach (Shot s in lures) Kill(s);
            foreach (Shot s in alerts) Kill(s);
        }

        // ---- Effects ----------------------------------------------------------------

        private void StepRain(float dt)
        {
            for (int i = 0; i < rain.Length; i++)
            {
                Vector2 p = rain[i].anchoredPosition;
                p.y -= rainSpeed[i] * dt;
                if (p.y < -CabHeight * 0.5f - 10f)
                    p = new Vector2(Random.Range(-CabWidth * 0.5f, CabWidth * 0.5f), CabHeight * 0.5f + 10f);
                rain[i].anchoredPosition = p;
            }
        }

        private void Burst(Vector2 at, Color color, int count)
        {
            foreach (Shot s in sparks)
            {
                if (count <= 0) break;
                if (s.live) continue;
                count--;
                s.live = true;
                s.life = 0.45f;
                s.rt.gameObject.SetActive(true);
                s.rt.anchoredPosition = at;
                float angle = Random.Range(0f, Mathf.PI * 2f);
                s.velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(90f, 200f);
                s.rt.GetComponent<Image>().color = color;
            }
        }

        private void StepSparks(float dt)
        {
            foreach (Shot s in sparks)
            {
                if (!s.live) continue;
                s.life -= dt;
                if (s.life <= 0f) { Kill(s); continue; }
                s.rt.anchoredPosition += s.velocity * dt;
                s.rt.localScale = Vector3.one * Mathf.Clamp01(s.life / 0.45f);
            }
            for (int i = 0; i < popups.Length; i++)
            {
                if (popupLife[i] <= 0f) continue;
                popupLife[i] -= dt;
                popups[i].rectTransform.anchoredPosition += new Vector2(0f, 40f * dt);
                popups[i].alpha = Mathf.Clamp01(popupLife[i] / 0.4f);
                if (popupLife[i] <= 0f) popups[i].text = string.Empty;
            }
        }

        private void Popup(Vector2 at, string text)
        {
            int slot = 0;
            for (int i = 1; i < popups.Length; i++)
                if (popupLife[i] < popupLife[slot]) slot = i;
            popups[slot].text = text;
            popups[slot].alpha = 1f;
            popups[slot].rectTransform.anchoredPosition = at;
            popups[slot].transform.SetAsLastSibling();
            popupLife[slot] = 0.9f;
        }

        private void StepBanner(float dt)
        {
            if (bannerLeft <= 0f) return;
            bannerLeft -= dt;
            banner.alpha = Mathf.Clamp01(bannerLeft / 0.4f);
            if (bannerLeft <= 0f) banner.text = string.Empty;
        }

        // ---- The phone: why it worked, and what stops it ----------------------------

        private void StartPhone()
        {
            step = Step.Phone;
            stateTime = 0f;
            phoneStage = 0;
            ClearProjectiles();
            filter.gameObject.SetActive(false);
            Flash(string.Empty, 0.01f);
        }

        private void TickPhone()
        {
            if (phoneStage == 0)
            {
                phoneStage = 1;
                phoneScreen.color = new Color(0.05f, 0.08f, 0.12f, 1f);
                phoneText.text = "<size=13><color=#9FB4C4>SIGN-IN REQUEST</color></size>\n\n<b>Is this you\nsigning in?</b>";
                approveButton.gameObject.SetActive(true);
                approveButton.color = new Color(0.20f, 0.60f, 0.95f, 1f);
                approveLabel.text = "<b>APPROVE</b>";
                phoneCaption.text = "The user entered their password on the fake page. The attacker tries it on the real site.";
                UiMotion.Pulse(phone, 0.06f);
            }
            else if (phoneStage == 1 && stateTime > 1.3f)
            {
                phoneStage = 2;
                approveButton.color = new Color(0.30f, 0.88f, 0.53f, 1f);
                approveLabel.text = "<b>APPROVED</b>";
                phoneText.text = UiTheme.OutcomeText("<b>SIGNED IN</b>", true) + "\n\n<size=13>Stolen password used</size>";
                phoneCaption.text = UiTheme.OutcomeText("<b>They approved a sign-in they did not start.</b>", true) + " The attacker gets in.";
                UiMotion.Pulse(approveButton.transform, 0.12f);
                if (Sfx.Instance != null) Sfx.Instance.PlayConfirm();
            }
            else if (phoneStage == 2 && stateTime > 3.0f)
            {
                phoneStage = 3;
                phoneScreen.color = new Color(0.20f, 0.05f, 0.05f, 1f);
                approveButton.gameObject.SetActive(false);
                phoneText.text = "<size=13><color=#9FB4C4>SECURITY KEY REQUIRED</color></size>\n\n" +
                    UiTheme.OutcomeText("<b>BLOCKED</b>", false) + "\n\n<size=13>Wrong website.\nKey refused.</size>";
                phoneCaption.text = UiTheme.OutcomeText("<b>With a security key, the same trick fails.</b>", false) + " The key checks the real website.";
                UiMotion.Pulse(phone, 0.08f);
                if (Sfx.Instance != null) Sfx.Instance.PlayDeny();
            }
            else if (phoneStage == 3 && stateTime > 5.0f)
            {
                phoneStage = 4;
                Win();
            }
        }

        private void Win()
        {
            if (Phase != State.Playing) return;
            int tickets = WinTickets + Mathf.Clamp(Mathf.RoundToInt(timeLeft / 3f), 0, 20) +
                lives * 2 + (StrikesAllowed - strikes) * 2;
            Finish(true, tickets, "PHISH LANDED",
                "The lures reached users who click links. A stolen password plus an unexpected approval let the attacker in.\n" +
                "<color=#FFC838>A security key that can't be phished, a spam filter and staff who report odd emails stop this.</color>");
        }

        private void Lose(string headline, string detail)
        {
            if (Phase != State.Playing) return;
            ClearProjectiles();
            Finish(false, ConsolationTickets + TicketsPerHit * hits, headline, detail);
        }

        protected override void ResolveForTest(bool win)
        {
            if (win)
            {
                hits = HitsToWin;
                Win();
            }
            else
            {
                strikes = StrikesAllowed;
                Lose("REPORTED", "Test loss.");
            }
        }

        /// <summary>Test hook: freeze the formation, stop dives, alerts and
        /// the spam filter, and make each send aim at a green inbox with a
        /// clear shot (one lure in flight at a time), so every send lands.</summary>
        public void LineUpForTest()
        {
            hazardsPaused = true;
            aimForTest = true;
            filter.gameObject.SetActive(false);
            ClearProjectiles();
            foreach (Inbox box in inboxes)
                if (box.state == InboxState.Enter || box.state == InboxState.Dive || box.state == InboxState.Return)
                    box.state = InboxState.Formation;
            StepInboxes(0f);
            launcherVel = 0f;
            Layout();
        }

        /// <summary>Test hook: press Fire without a key. After LineUpForTest
        /// the launcher first moves under a green inbox nothing blocks.</summary>
        public bool SendForTest()
        {
            if (step != Step.Play) return false;
            if (aimForTest)
            {
                // One lure at a time: a second lure aimed at the same inbox
                // would fly on past it once it pops and could hit the one behind.
                foreach (Shot lure in lures) if (lure.live) return false;
                Inbox target = ClearGreen();
                if (target == null) return false;
                launcherX = target.pos.x;
            }
            cooldown = 0f;
            return Send();
        }

        private Inbox ClearGreen()
        {
            foreach (Inbox box in inboxes)
            {
                if (!box.green || box.state != InboxState.Formation) continue;
                bool blocked = false;
                foreach (Inbox other in inboxes)
                    if (other != box && Hittable(other) && other.pos.y < box.pos.y &&
                        Mathf.Abs(other.pos.x - box.pos.x) < InboxWidth + 8f) blocked = true;
                if (!blocked) return box;
            }
            return null;
        }

        /// <summary>Test hook: the phone sequence is playing.</summary>
        public bool ShowingPhone => step == Step.Phone;

        // ---- Drawing ----------------------------------------------------------------

        private void Layout()
        {
            if (launcher == null) return;
            launcher.anchoredPosition = new Vector2(launcherX, LauncherY - launcherKick * 4f);
            launcher.localRotation = Quaternion.Euler(0f, 0f, -launcherVel * 0.02f);
            if (filter != null) filter.anchoredPosition = new Vector2(Mathf.Clamp(filterX, -CabWidth, CabWidth), FilterY);
            if (inboxes != null)
                foreach (Inbox box in inboxes)
                    if (box.state != InboxState.Hidden) box.rt.anchoredPosition = box.pos;
        }

        private void RefreshStatus()
        {
            var strikesText = new System.Text.StringBuilder();
            for (int i = 0; i < StrikesAllowed; i++)
                strikesText.Append(i < strikes ? UiTheme.OutcomeText("×", false) + " " : "<color=#3A4654>×</color> ");
            var livesText = new System.Text.StringBuilder();
            for (int i = 0; i < LivesAtStart; i++)
                livesText.Append(i < lives ? "<color=#38D1FF>●</color> " : "<color=#3A4654>●</color> ");
            int seconds = Mathf.CeilToInt(Mathf.Max(0f, timeLeft));
            SetStatus($"WAVE {wave + 1}/{Waves.Length}  ·  CLICKED {hits}/{HitsToWin}  ·  " +
                $"REPORTED {strikesText} ·  LIVES {livesText} ·  {seconds / 60}:{seconds % 60:00}");
        }

        private void RefreshPhone()
        {
            if (phoneText == null) return;
            phoneScreen.color = new Color(0.05f, 0.08f, 0.12f, 1f);
            approveButton.gameObject.SetActive(false);
            phoneText.text = $"<size=13><color=#9FB4C4>LURES CLICKED</color></size>\n\n<size=40><b>{hits}</b></size>\n<size=13>phishing emails</size>";
            phoneCaption.text = hits == 0
                ? "A fake sign-in message tries to steal a password."
                : "Each lure that lands is a chance someone types their password into the fake page.";
        }
    }
}
