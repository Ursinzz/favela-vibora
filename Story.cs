using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using URandom = UnityEngine.Random;

namespace FavelaVibora
{
    public static class Story
    {
        // =====================================================================
        //  AJUSTES FÁCEIS (mexa aqui se quiser mudar algo)
        // =====================================================================
        const float TiredAfterSeconds = 25f;   // depois de quanto tempo o Ursinz cansa na fuga
        const float JuanChaseSpeed = 2.1f;     // velocidade do Juan no começo da perseguição
        const float JuanSurgeSpeed = 2.8f;     // velocidade do Juan quando o Ursinz cansa
        const float PlayerTiredSpeed = 1.2f;   // velocidade do Ursinz cansado
        const float TalkDistance = 1.6f;       // distância pra conversar
        const float DogEarY = 0.42f;           // altura das orelhas do Caramelo
        const float DogTailX = -0.50f;         // posição do rabinho do Caramelo

        // IDs de cor do Among Us
        const int cRed = 0, cBlue = 1, cGreen = 2, cPink = 3, cOrange = 4, cYellow = 5, cBlack = 6,
                  cWhite = 7, cPurple = 8, cBrown = 9, cCyan = 10, cLime = 11, cMaroon = 12,
                  cRose = 13, cBanana = 14, cGray = 15, cTan = 16, cCoral = 17;

        // =====================================================================
        //  TIPOS
        // =====================================================================
        class Npc
        {
            public string id, name;
            public PlayerControl pc;
            public bool dead, hold, talked, secondary;
            public Vector2 home;
            public int mode;            // 0 parado, 1 vagando, 2 patrulha, 3 perseguindo o jogador
            public Vector2 tgt;
            public float wait;
            public Vector2[] path;
            public int pi;
        }

        class Page
        {
            public string who, text;
            public string[] opts, reps;
        }

        class Spot
        {
            public Vector2 pos;
            public float r;
            public string prompt;
            public Func<bool> enabled;
            public Action act;
        }

        class Label { public string text; public Vector2 pos; }

        class Amb
        {
            public GameObject go;
            public int phase;
            public float t;
            public bool stops, locks, stopFired;
            public Action onStop, onDone;
            public SpriteRenderer l1, l2;
            public float blink;
        }

        // =====================================================================
        //  ESTADO
        // =====================================================================
        static bool active;
        static float readyT;
        static GameObject root, tape;
        static Sprite white;
        static Texture2D whiteTex;
        static readonly List<Npc> npcs = new List<Npc>();
        static readonly List<Spot> spots = new List<Spot>();
        static readonly List<Label> labels = new List<Label>();
        static readonly List<GameObject> boxObjs = new List<GameObject>();
        static readonly List<GameObject> boxTaken = new List<GameObject>();
        static GameObject carriedBox, bodyPedro;
        static readonly List<GameObject> extraBodies = new List<GameObject>();

        static int obj;
        static bool carrying;
        static int deposited;
        static float origSpeed = 2.5f;
        static bool ambPassDone, confrontDone, chasing, tired, rockActive, ended;
        static float chaseT;
        static Color tint = new Color(0, 0, 0, 0);

        // diálogo
        static bool talking;
        static List<Page> pages;
        static int pi;
        static Action onEnd;
        static string replyText, replySpeaker, chosenText;

        // minigame de pizza
        static bool mgActive;
        static int mgTarget, mgDone, served;
        static string mgOrder, mgCust, mgFeedback;
        static float mgFeedbackT;
        static bool mgWaitNext;
        static readonly string[] pizzas = { "Calabresa", "Frango", "Portuguesa", "Quatro Queijos" };
        static readonly string[] custNames = { "Dona Maria", "Seu Zé", "Luana", "Marcos", "Tia Neide", "Bruninho", "Dona Cida", "Tiago" };
        static readonly string[] orderPhrases = {
            "Oi, Ursinz! Me vê uma pizza de {0}!",
            "Hoje o dia pede uma de {0}, por favor!",
            "Quero uma de {0}, bem quentinha!",
            "Ursinz, separa uma de {0} pra mim!" };

        // ambulância / apagão / toast / cutscenes
        static Amb amb;
        static bool blackoutActive;
        static float blackoutA, blackoutT;
        static int blackoutStage;
        static string blackoutText;
        static Action blackoutMid, blackoutEnd;
        static string toast;
        static float toastT;
        static float rockT;
        static GameObject rockGo;
        static Vector2 rockFrom;
        static float policeT;
        static bool policeActive, endPanel;

        static GUIStyle sLabel, sBox, sBtn, sBig;

        public static void Err(Exception e)
        {
            try { Plugin.Logger.LogError(e.ToString()); } catch { }
        }

        static void Try(Action a)
        {
            try { a(); } catch (Exception e) { try { Plugin.Logger.LogWarning(e.Message); } catch { } }
        }

        // =====================================================================
        //  LOOP PRINCIPAL
        // =====================================================================
        public static void Tick()
        {
            bool inMira = false;
            try
            {
                inMira = AmongUsClient.Instance != null
                    && AmongUsClient.Instance.NetworkMode == NetworkModes.FreePlay
                    && ShipStatus.Instance != null
                    && PlayerControl.LocalPlayer != null
                    && GameData.Instance != null
                    && HatManager.Instance != null
                    && ShipStatus.Instance.Type == ShipStatus.MapType.Hq;
            }
            catch { inMira = false; }

            if (!inMira)
            {
                if (active) Cleanup();
                readyT = 0f;
                return;
            }

            if (!active)
            {
                readyT += Time.deltaTime;
                if (readyT > 1.2f) Begin();
                return;
            }

            Run(Time.deltaTime);
        }

        static void Cleanup()
        {
            active = false;
            Try(() => { if (PlayerControl.LocalPlayer != null) { PlayerControl.LocalPlayer.MyPhysics.Speed = origSpeed; PlayerControl.LocalPlayer.moveable = true; } });
            Try(() => { if (root != null) UnityEngine.Object.Destroy(root); });
            npcs.Clear(); spots.Clear(); labels.Clear(); boxObjs.Clear(); boxTaken.Clear(); extraBodies.Clear();
            root = null; tape = null; carriedBox = null; bodyPedro = null; amb = null; rockGo = null;
            talking = false; mgActive = false; blackoutActive = false; chasing = false; rockActive = false;
            policeActive = false; endPanel = false; tint = new Color(0, 0, 0, 0);
        }

        // =====================================================================
        //  CONSTRUÇÃO DO MUNDO
        // =====================================================================
        static void MakeWhite()
        {
            var t = new Texture2D(2, 2);
            for (int x = 0; x < 2; x++) for (int y = 0; y < 2; y++) t.SetPixel(x, y, Color.white);
            t.Apply();
            t.hideFlags = HideFlags.HideAndDontSave;
            whiteTex = t;
            white = Sprite.Create(t, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
            white.hideFlags = HideFlags.HideAndDontSave;
        }

        static int ShipLayer()
        {
            int l = LayerMask.NameToLayer("Ship");
            return l < 0 ? 9 : l;
        }

        static Color C(float r, float g, float b, float a = 1f) { return new Color(r, g, b, a); }

        static GameObject R(float x, float y, float w, float h, Color c, int order, bool solid = false, Transform parent = null)
        {
            var go = new GameObject("r");
            go.transform.SetParent(parent != null ? parent : root.transform);
            go.transform.position = new Vector3(x, y, 0f);
            go.transform.localScale = new Vector3(w, h, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = white; sr.color = c; sr.sortingOrder = order;
            if (solid)
            {
                go.layer = ShipLayer();
                var bc = go.AddComponent<BoxCollider2D>();
                bc.size = new Vector2(1f, 1f);
            }
            return go;
        }

        static void Inv(float x, float y, float w, float h)
        {
            var go = new GameObject("w");
            go.transform.SetParent(root.transform);
            go.transform.position = new Vector3(x, y, 0f);
            go.transform.localScale = new Vector3(w, h, 1f);
            go.layer = ShipLayer();
            var bc = go.AddComponent<BoxCollider2D>();
            bc.size = new Vector2(1f, 1f);
        }

        static GameObject Child(Transform parent, float lx, float ly, float w, float h, Color c, int order, float rot = 0f)
        {
            var go = new GameObject("p");
            go.transform.SetParent(parent);
            go.transform.localPosition = new Vector3(lx, ly, 0f);
            go.transform.localRotation = Quaternion.Euler(0f, 0f, rot);
            go.transform.localScale = new Vector3(w, h, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = white; sr.color = c; sr.sortingOrder = order;
            return go;
        }

        static void Sign(string text, float x, float y)
        {
            labels.Add(new Label { text = text, pos = new Vector2(x, y) });
        }

        static void BuildMap()
        {
            var dirt = C(0.52f, 0.42f, 0.32f);
            var asphalt = C(0.22f, 0.22f, 0.24f);
            var sidewalk = C(0.62f, 0.62f, 0.58f);

            R(0, 0, 70, 56, dirt, -100);
            R(0, 0, 48, 5.2f, asphalt, -99);
            R(0, 3.05f, 48, 0.9f, sidewalk, -99);
            R(0, -3.25f, 48, 1.3f, sidewalk, -99);
            for (float x = -20f; x <= 20f; x += 4f) R(x, 0, 1.6f, 0.12f, C(0.9f, 0.8f, 0.2f), -98);

            // limites do mapa
            Inv(0, 16.4f, 52, 1f);
            Inv(0, -14.5f, 52, 1f);
            Inv(-22.3f, 1, 1f, 52);
            Inv(22.3f, 1, 1f, 52);

            // morro decorativo ao fundo (poucos objetos pra não pesar)
            var rnd = new System.Random(7);
            Color[] pal = {
                C(0.85f,0.45f,0.25f), C(0.30f,0.55f,0.80f), C(0.90f,0.75f,0.25f), C(0.45f,0.70f,0.45f),
                C(0.80f,0.40f,0.55f), C(0.65f,0.65f,0.70f), C(0.35f,0.35f,0.55f) };
            for (int i = 0; i < 26; i++)
            {
                float bx = -24f + i * 1.9f;
                float h = 2.2f + (float)rnd.NextDouble() * 3f;
                R(bx, 17.4f + h * 0.5f, 1.7f, h, pal[rnd.Next(pal.Length)], -97);
                R(bx, 17.9f + h * 0.5f, 0.35f, 0.35f, C(1f, 0.95f, 0.6f), -96);
            }
            for (int i = 0; i < 8; i++)
            {
                float by = -13.5f - (float)rnd.NextDouble() * 2f;
                R(-22f + i * 6.2f, by, 3f, 2.4f, pal[rnd.Next(pal.Length)], -97);
            }

            // ---------------- BAR (x -17..-7, y 3.5..9.7) ----------------
            var barC = C(0.20f, 0.55f, 0.35f);
            R(-12, 6.6f, 9.6f, 6f, C(0.55f, 0.36f, 0.20f), -98);
            R(-15f, 3.7f, 4f, 0.4f, barC, -90, true);
            R(-9f, 3.7f, 4f, 0.4f, barC, -90, true);
            R(-14.9f, 9.5f, 4.2f, 0.4f, barC, -90, true);
            R(-9.1f, 9.5f, 4.2f, 0.4f, barC, -90, true);
            R(-16.8f, 6.6f, 0.4f, 6.2f, barC, -90, true);
            R(-7.2f, 6.6f, 0.4f, 6.2f, barC, -90, true);
            R(-13.5f, 7.0f, 6f, 0.6f, C(0.40f, 0.25f, 0.12f), -80, true);      // balcão
            R(-8.8f, 5.0f, 1.0f, 1.0f, C(0.40f, 0.25f, 0.12f), -80, true);     // mesa do Gelado
            R(-8.8f, 5.0f, 0.25f, 0.35f, C(0.8f, 0.1f, 0.1f), -79);            // coca na mesa
            R(-15f, 7.0f, 0.25f, 0.35f, C(0.8f, 0.1f, 0.1f), -79);
            R(-11.5f, 7.0f, 0.25f, 0.35f, C(0.8f, 0.1f, 0.1f), -79);
            Sign("BAR DO JUAN", -12f, 3.1f);

            // ---------------- FUNDOS DO BAR (y 9.7..15.7) ----------------
            R(-12, 12.6f, 9.6f, 6f, C(0.50f, 0.50f, 0.50f), -98);
            R(-12f, 15.7f, 10f, 0.4f, barC, -90, true);
            R(-16.8f, 12.7f, 0.4f, 6f, barC, -90, true);
            R(-7.2f, 12.7f, 0.4f, 6f, barC, -90, true);
            R(-12f, 13.6f, 1.8f, 1.8f, C(0.35f, 0.35f, 0.38f), -97);           // quadrado cinza
            Sign("FUNDOS", -12f, 15.2f);

            // ---------------- PADARIA (x -3..6) ----------------
            var padC = C(0.90f, 0.70f, 0.20f);
            R(1.5f, 6.6f, 8.6f, 6f, C(0.92f, 0.87f, 0.72f), -98);
            R(-1.4f, 3.7f, 3.2f, 0.4f, padC, -90, true);
            R(4.1f, 3.7f, 3.8f, 0.4f, padC, -90, true);
            R(1.5f, 9.5f, 9f, 0.4f, padC, -90, true);
            R(-2.8f, 6.6f, 0.4f, 6.2f, padC, -90, true);
            R(5.8f, 6.6f, 0.4f, 6.2f, padC, -90, true);
            R(0.8f, 6.4f, 5.5f, 0.6f, C(0.55f, 0.35f, 0.2f), -80, true);       // balcão
            R(1.5f, 9.0f, 3f, 0.5f, C(0.25f, 0.25f, 0.27f), -80);              // forno
            for (int i = 0; i < 4; i++) R(-0.5f + i * 1.1f, 6.4f, 0.5f, 0.25f, C(0.85f, 0.6f, 0.3f), -79); // pães
            Sign("PADARIA", 1.2f, 3.1f);

            // ---------------- CASA DO URSINZ (x 10..19) ----------------
            var casaC = C(0.35f, 0.55f, 0.85f);
            R(14.5f, 6.6f, 8.6f, 6f, C(0.80f, 0.80f, 0.88f), -98);
            R(11.65f, 3.7f, 3.3f, 0.4f, casaC, -90, true);
            R(17.15f, 3.7f, 3.7f, 0.4f, casaC, -90, true);
            R(14.5f, 9.5f, 9f, 0.4f, casaC, -90, true);
            R(10.2f, 6.6f, 0.4f, 6.2f, casaC, -90, true);
            R(18.8f, 6.6f, 0.4f, 6.2f, casaC, -90, true);
            R(12.0f, 7.5f, 1.1f, 2.2f, C(0.70f, 0.80f, 0.95f), -80);           // colchão
            R(12.0f, 8.3f, 0.7f, 0.4f, C(1f, 1f, 1f), -79);                    // travesseiro
            R(17.2f, 8.9f, 1.4f, 0.7f, C(0.08f, 0.08f, 0.1f), -80, true);      // televisão
            R(17.2f, 8.9f, 1.2f, 0.5f, C(0.25f, 0.45f, 0.65f), -79);
            Sign("CASA DO URSINZ", 14.2f, 3.1f);

            // ---------------- CAMPINHO (x -17..-5, y -12.5..-4.5) ----------------
            R(-11f, -8.5f, 12f, 8f, C(0.20f, 0.55f, 0.22f), -98);
            R(-11f, -4.55f, 12f, 0.12f, C(1f, 1f, 1f), -97);
            R(-11f, -12.45f, 12f, 0.12f, C(1f, 1f, 1f), -97);
            R(-16.95f, -8.5f, 0.12f, 8f, C(1f, 1f, 1f), -97);
            R(-5.05f, -8.5f, 0.12f, 8f, C(1f, 1f, 1f), -97);
            R(-11f, -8.5f, 0.12f, 8f, C(1f, 1f, 1f), -97);
            R(-11f, -8.5f, 1.6f, 1.6f, C(1f, 1f, 1f, 0.25f), -97);
            R(-17.3f, -8.5f, 0.5f, 2.6f, C(0.8f, 0.8f, 0.8f), -80, true);      // trave
            R(-4.7f, -8.5f, 0.5f, 2.6f, C(0.8f, 0.8f, 0.8f), -80, true);
            R(-10f, -7.5f, 0.3f, 0.3f, C(1f, 1f, 1f), -79);                    // bola
            Sign("CAMPINHO", -11f, -4.1f);

            // ---------------- BARRAQUINHA DE PIZZA ----------------
            R(7f, -3.5f, 3.2f, 0.7f, C(0.80f, 0.15f, 0.15f), -80, true);
            R(7f, -3.5f, 3.2f, 0.2f, C(1f, 1f, 1f), -79);
            R(5.3f, -4.3f, 0.15f, 1.5f, C(0.45f, 0.30f, 0.15f), -80, true);
            R(8.7f, -4.3f, 0.15f, 1.5f, C(0.45f, 0.30f, 0.15f), -80, true);
            R(7f, -5.1f, 3.4f, 0.15f, C(0.45f, 0.30f, 0.15f), -80, true);
            R(6.4f, -3.5f, 0.6f, 0.45f, C(0.95f, 0.8f, 0.4f), -78);            // caixas de pizza
            R(7.2f, -3.5f, 0.6f, 0.45f, C(0.95f, 0.8f, 0.4f), -78);
            Sign("PIZZA DO URSINZ", 7f, -5.7f);

            // casas decorativas ao sul / leste
            R(14.5f, -8.5f, 8f, 5f, C(0.85f, 0.55f, 0.30f), -90, true);
            R(14.5f, -6.3f, 8f, 0.3f, C(0.6f, 0.35f, 0.2f), -89);
            R(12.5f, -8.5f, 0.9f, 0.9f, C(0.9f, 0.95f, 1f), -88);
            R(16.5f, -8.5f, 0.9f, 0.9f, C(0.9f, 0.95f, 1f), -88);
            R(4f, -9.5f, 6f, 4f, C(0.75f, 0.35f, 0.45f), -90, true);
            R(4f, -9.5f, 0.9f, 0.9f, C(0.9f, 0.95f, 1f), -88);

            // fita da polícia (aparece a partir do objetivo 9)
            tape = new GameObject("tape");
            tape.transform.SetParent(root.transform);
            var ty = C(0.95f, 0.85f, 0.1f);
            R(-3f, -1.3f, 4.2f, 0.12f, ty, -60, false, tape.transform);
            R(-3f, -3.2f, 4.2f, 0.12f, ty, -60, false, tape.transform);
            R(-5.1f, -2.25f, 0.12f, 1.9f, ty, -60, false, tape.transform);
            R(-0.9f, -2.25f, 0.12f, 1.9f, ty, -60, false, tape.transform);
            tape.SetActive(false);

            // caixas do objetivo 3
            Vector2[] bp = { new Vector2(-15.2f, 11.2f), new Vector2(-9.0f, 14.4f), new Vector2(-15.4f, 14.5f), new Vector2(-8.8f, 11.3f) };
            for (int i = 0; i < 4; i++)
            {
                var b = R(bp[i].x, bp[i].y, 0.7f, 0.7f, C(0.65f, 0.45f, 0.22f), -70);
                boxObjs.Add(b);
                int idx = i;
                spots.Add(new Spot
                {
                    pos = bp[i], r = 1.1f, prompt = "[E] Pegar caixa",
                    enabled = () => obj == 3 && !carrying && boxObjs[idx] != null && boxObjs[idx].activeSelf,
                    act = () => { boxObjs[idx].SetActive(false); carrying = true; ShowCarried(true); }
                });
            }
            spots.Add(new Spot
            {
                pos = new Vector2(-12f, 13.6f), r = 1.5f, prompt = "[E] Colocar caixa",
                enabled = () => obj == 3 && carrying,
                act = DepositBox
            });

            spots.Add(new Spot
            {
                pos = new Vector2(7f, -4.5f), r = 1.6f, prompt = "[E] Atender clientes",
                enabled = () => (obj == 6 || obj == 8) && !mgActive,
                act = StartMinigame
            });
            spots.Add(new Spot
            {
                pos = new Vector2(12.0f, 7.4f), r = 1.6f, prompt = "[E] Dormir",
                enabled = () => obj == 5 || obj == 12,
                act = Sleep
            });
        }

        // =====================================================================
        //  NPCs
        // =====================================================================
        static string FindCosmetic(int kind, params string[] keys)
        {
            string fallback = kind == 0 ? "hat_NoHat" : (kind == 1 ? "skin_None" : "visor_EmptyVisor");
            try
            {
                if (kind == 0)
                {
                    var a = HatManager.Instance.allHats;
                    for (int i = 0; i < a.Count; i++)
                    {
                        string s = ((a[i].ProdId ?? "") + " " + (a[i].name ?? "")).ToLowerInvariant();
                        foreach (var k in keys) if (s.Contains(k)) return a[i].ProdId;
                    }
                }
                else if (kind == 1)
                {
                    var a = HatManager.Instance.allSkins;
                    for (int i = 0; i < a.Count; i++)
                    {
                        string s = ((a[i].ProdId ?? "") + " " + (a[i].name ?? "")).ToLowerInvariant();
                        foreach (var k in keys) if (s.Contains(k)) return a[i].ProdId;
                    }
                }
                else
                {
                    var a = HatManager.Instance.allVisors;
                    for (int i = 0; i < a.Count; i++)
                    {
                        string s = ((a[i].ProdId ?? "") + " " + (a[i].name ?? "")).ToLowerInvariant();
                        foreach (var k in keys) if (s.Contains(k)) return a[i].ProdId;
                    }
                }
            }
            catch { }
            return fallback;
        }

        static void DumpCosmetics()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("=== CHAPÉUS ===");
                var h = HatManager.Instance.allHats;
                for (int i = 0; i < h.Count; i++) sb.AppendLine(h[i].ProdId + "  |  " + h[i].name);
                sb.AppendLine("=== ROUPAS ===");
                var s = HatManager.Instance.allSkins;
                for (int i = 0; i < s.Count; i++) sb.AppendLine(s[i].ProdId + "  |  " + s[i].name);
                sb.AppendLine("=== VISORES ===");
                var v = HatManager.Instance.allVisors;
                for (int i = 0; i < v.Count; i++) sb.AppendLine(v[i].ProdId + "  |  " + v[i].name);
                File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath, "BepInEx", "favela_cosmeticos.txt"), sb.ToString());
            }
            catch { }
        }

        static Npc SpawnNpc(string id, string name, int color, Vector2 pos, string[] hat, string[] skin, string[] visor, bool showName, bool secondary = false)
        {
            var pc = UnityEngine.Object.Instantiate(AmongUsClient.Instance.PlayerPrefab);
            pc.PlayerId = (byte)GameData.Instance.GetAvailableId();
            var data = GameData.Instance.AddDummy(pc);
            AmongUsClient.Instance.Spawn(pc, -2, InnerNet.SpawnFlags.None);
            pc.isDummy = true;
            pc.transform.position = new Vector3(pos.x, pos.y, pos.y / 1000f);
            Try(() => { var db = pc.GetComponent<DummyBehaviour>(); if (db != null) db.enabled = false; });
            Try(() => pc.NetTransform.enabled = false);
            pc.SetName(name);
            pc.SetColor(color);
            if (hat != null) Try(() => pc.SetHat(FindCosmetic(0, hat), color));
            if (skin != null) Try(() => pc.SetSkin(FindCosmetic(1, skin), color));
            if (visor != null) Try(() => pc.SetVisor(FindCosmetic(2, visor), color));
            Try(() => { if (data != null) data.PlayerName = name; });
            if (!showName) Try(() => pc.cosmetics.nameText.gameObject.SetActive(false));
            Try(() => pc.MyPhysics.Speed = 1.3f);
            var n = new Npc { id = id, name = name, pc = pc, home = pos, secondary = secondary, tgt = pos };
            npcs.Add(n);
            return n;
        }

        static Npc Get(string id)
        {
            foreach (var n in npcs) if (n.id == id) return n;
            return null;
        }

        static Vector2 NpcPos(Npc n) { return (Vector2)n.pc.transform.position; }

        static void Place(Npc n, Vector2 p)
        {
            if (n == null || n.pc == null) return;
            n.pc.transform.position = new Vector3(p.x, p.y, p.y / 1000f);
            Try(() => { n.pc.MyPhysics.body.position = p; n.pc.MyPhysics.body.velocity = Vector2.zero; });
        }

        static void Hide(Npc n) { n.hold = true; Place(n, new Vector2(-300f, -300f)); }

        static void BuildNpcs()
        {
            var juan = SpawnNpc("juan", "Juan", cBlack, new Vector2(-13.5f, 8.1f), new[] { "beret", "boina", "mustache" }, new[] { "suit" }, new[] { "mustache" }, true);
            var gel = SpawnNpc("gelado", "Gelado", cCyan, new Vector2(-9.8f, 5.0f), null, new[] { "box", "caixa", "cardboard", "cashier" }, null, true);
            var pad = SpawnNpc("padeira", "Padeira", cRose, new Vector2(1.0f, 8.0f), new[] { "chef" }, new[] { "apron", "chef", "cook" }, null, true);
            var seg = SpawnNpc("seguranca", "Segurança", cPurple, new Vector2(-8f, -0.8f), new[] { "police", "security", "guard" }, new[] { "security", "guard", "police" }, null, true);
            var ped = SpawnNpc("pedro", "Pedro", cRed, new Vector2(-11f, -8.5f), new[] { "baseball", "cap" }, null, null, true);
            var car = SpawnNpc("caramelo", "Caramelo", cTan, new Vector2(-10.4f, 2.9f), null, null, null, true);
            var slap = SpawnNpc("slap", "SLAP", cPurple, new Vector2(12f, 0.8f), new[] { "pompadour", "quiff", "elvis", "hair" }, new[] { "suit" }, null, true);

            seg.mode = 2;
            seg.path = new[] { new Vector2(-8f, -0.8f), new Vector2(8f, -0.8f) };
            Try(() => seg.pc.MyPhysics.Speed = 1.1f);

            // orelhas e rabinho do Caramelo
            var brown = C(0.45f, 0.27f, 0.10f);
            Child(car.pc.transform, -0.30f, DogEarY, 0.22f, 0.40f, brown, 8, 20f);
            Child(car.pc.transform, 0.30f, DogEarY, 0.22f, 0.40f, brown, 8, -20f);
            Child(car.pc.transform, DogTailX, -0.05f, 0.40f, 0.12f, brown, -1, 25f);

            // moradores (sem traje), andando pela rua
            int[] cols = { cBlue, cGreen, cOrange, cYellow, cLime };
            for (int i = 0; i < 5; i++)
            {
                var s = SpawnNpc("sec" + i, "Morador", cols[i], new Vector2(-14f + i * 7f, (i % 2 == 0) ? 1.2f : -1.2f), null, null, null, false, true);
                s.mode = 1;
                s.tgt = new Vector2(URandom.Range(-18f, 18f), URandom.Range(-2f, 2.2f));
            }
        }

        // =====================================================================
        //  CORPOS / AMBULÂNCIA
        // =====================================================================
        static GameObject MakeBody(int color, Vector2 p)
        {
            try
            {
                DeadBody proto = null;
                var allBodies = Resources.FindObjectsOfTypeAll<DeadBody>();
                if (allBodies != null && allBodies.Length > 0) proto = allBodies[0];
                if (proto == null) return null;
                var b = UnityEngine.Object.Instantiate(proto);
                b.enabled = true;
                b.ParentId = 250;
                Try(() => b.Reported = true);
                Try(() => { foreach (var r in b.bodyRenderers) PlayerMaterial.SetColors(color, r); });
                Try(() => PlayerMaterial.SetColors(color, b.bloodSplatter));
                b.transform.position = new Vector3(p.x, p.y, p.y / 1000f);
                return b.gameObject;
            }
            catch (Exception e) { Err(e); return null; }
        }

        static void SpawnAmb(bool stops, bool locks, Action onStop, Action onDone)
        {
            if (amb != null && amb.go != null) UnityEngine.Object.Destroy(amb.go);
            var g = new GameObject("ambulancia");
            g.transform.SetParent(root.transform);
            g.transform.position = new Vector3(-26f, -1.3f, 0f);
            Child(g.transform, 0, 0, 3.6f, 1.6f, C(0.97f, 0.97f, 0.97f), 25);
            Child(g.transform, 1.3f, 0, 0.9f, 1.4f, C(0.65f, 0.80f, 0.92f), 26);
            Child(g.transform, -0.4f, 0, 0.9f, 0.28f, C(0.85f, 0.1f, 0.1f), 26);
            Child(g.transform, -0.4f, 0, 0.28f, 0.9f, C(0.85f, 0.1f, 0.1f), 26);
            var a = new Amb { go = g, stops = stops, locks = locks, onStop = onStop, onDone = onDone };
            a.l1 = Child(g.transform, -0.3f, 0.95f, 0.5f, 0.25f, C(1f, 0.1f, 0.1f), 27).GetComponent<SpriteRenderer>();
            a.l2 = Child(g.transform, 0.5f, 0.95f, 0.5f, 0.25f, C(0.1f, 0.3f, 1f), 27).GetComponent<SpriteRenderer>();
            amb = a;
        }

        static void UpdateAmb(float dt)
        {
            if (amb == null) return;
            var a = amb;
            a.blink += dt;
            bool on = ((int)(a.blink * 4f)) % 2 == 0;
            a.l1.color = on ? C(1f, 0.1f, 0.1f) : C(0.3f, 0.05f, 0.05f);
            a.l2.color = on ? C(0.1f, 0.15f, 0.4f) : C(0.15f, 0.4f, 1f);
            var p = a.go.transform.position;
            if (a.phase == 0)
            {
                p.x += 7f * dt;
                if (a.stops && p.x >= -3.2f) { p.x = -3.2f; a.phase = 1; a.t = 0f; }
                else if (!a.stops && p.x > 26f) a.phase = 3;
            }
            else if (a.phase == 1)
            {
                if (!a.stopFired) { a.stopFired = true; if (a.onStop != null) a.onStop(); }
                a.t += dt;
                if (a.t > 2.8f) a.phase = 2;
            }
            else if (a.phase == 2)
            {
                p.x += 7f * dt;
                if (p.x > 26f) a.phase = 3;
            }
            a.go.transform.position = p;
            if (a.phase == 3)
            {
                UnityEngine.Object.Destroy(a.go);
                amb = null;
                if (a.onDone != null) a.onDone();
            }
        }

        // =====================================================================
        //  INÍCIO
        // =====================================================================
        static void Begin()
        {
            active = true;
            ended = false; obj = 0; carrying = false; deposited = 0; served = 0;
            ambPassDone = false; confrontDone = false; chasing = false; tired = false; rockActive = false;
            talking = false; mgActive = false; blackoutActive = false; policeActive = false; endPanel = false;
            amb = null;

            MakeWhite();
            root = new GameObject("FavelaViboraRoot");

            // esconde o mapa original da Mira HQ
            Try(() => { foreach (var r in ShipStatus.Instance.GetComponentsInChildren<Renderer>(true)) r.enabled = false; });
            Try(() => { foreach (var c in ShipStatus.Instance.GetComponentsInChildren<Collider2D>(true)) c.enabled = false; });

            // esconde jogadores/dummies que já existiam no modo prática
            Try(() =>
            {
                var all = PlayerControl.AllPlayerControls;
                for (int i = 0; i < all.Count; i++)
                {
                    var p = all[i];
                    if (p == null || p.AmOwner) continue;
                    var db = p.GetComponent<DummyBehaviour>();
                    if (db != null) db.enabled = false;
                    p.transform.position = new Vector3(-400f, -400f, 0f);
                }
            });

            DumpCosmetics();
            BuildMap();
            BuildNpcs();

            var lp = PlayerControl.LocalPlayer;
            Try(() => origSpeed = lp.MyPhysics.Speed);
            Try(() => lp.SetName("Ursinz"));
            Try(() => lp.SetColor(cBrown));
            Try(() => lp.NetTransform.SnapTo(new Vector2(6.2f, -4.6f)));

            SetObj(1);
            Say("Você é o Ursinz, vendedor de pizza da favela Víbora. Aperte E para interagir.", 7f);
            Plugin.Logger.LogInfo("Modo historia da Favela Vibora iniciado!");
        }

        // =====================================================================
        //  OBJETIVOS
        // =====================================================================
        static void SetObj(int n)
        {
            obj = n;
            if (tape != null) tape.SetActive(n >= 9);
            switch (n)
            {
                case 5: tint = C(0.95f, 0.50f, 0.10f, 0.20f); break;
                case 11: tint = C(0.90f, 0.40f, 0.10f, 0.22f); break;
                case 12: tint = C(0.05f, 0.05f, 0.25f, 0.38f); break;
                case 13: case 14: tint = C(0.02f, 0.02f, 0.18f, 0.55f); break;
                default: tint = new Color(0, 0, 0, 0); break;
            }
        }

        static int TalkedCount()
        {
            int c = 0;
            foreach (var n in npcs) if (!n.secondary && n.talked) c++;
            return c;
        }

        static string ObjText()
        {
            switch (obj)
            {
                case 1: return "OBJETIVO 1: Conversar com todos (" + TalkedCount() + "/7). Comece pelo bar!";
                case 2: return "OBJETIVO 2: Vá falar com o Juan no bar.";
                case 3: return "OBJETIVO 3: Junte 4 caixas nos fundos do bar e coloque no quadrado cinza (" + deposited + "/4).";
                case 4: return "OBJETIVO 4: Vá ver o que aconteceu na rua e fale com o Gelado.";
                case 5: return "OBJETIVO 5: Vá dormir na sua casa (colchão).";
                case 6: return "OBJETIVO 6: Venda pizzas na sua barraca (" + Math.Min(served, 6) + "/6).";
                case 8: return "OBJETIVO 8: Continue vendendo pizzas (" + Math.Max(0, served - 6) + "/4).";
                case 9: return "OBJETIVO 9: Vá à padaria comprar ingredientes.";
                case 10: return "OBJETIVO 10: Volte ao bar e tome uma coca com o Gelado.";
                case 11: return "OBJETIVO 11: Gritos do Segurança! Corra até a rua!";
                case 12: return "OBJETIVO 12: Hora de dormir. O Gelado vai dormir na sua casa.";
                case 13: return "OBJETIVO 13: Madrugada, 3h. Vá lá fora ver o que está acontecendo.";
                case 14: return "OBJETIVO 14: CORRA! Fuja do Juan!";
                default: return "";
            }
        }

        static void Say(string t, float secs) { toast = t; toastT = secs; }

        // =====================================================================
        //  DIÁLOGOS
        // =====================================================================
        static Page P(string who, string text) { return new Page { who = who, text = text }; }
        static Page Ask(string who, string text, string a, string ra, string b, string rb)
        {
            return new Page { who = who, text = text, opts = new[] { a, b }, reps = new[] { ra, rb } };
        }

        static void StartTalk(List<Page> p, Action end)
        {
            pages = p; pi = 0; onEnd = end; replyText = null; chosenText = null;
            talking = true;
        }

        static void Advance()
        {
            if (replyText != null) { replyText = null; chosenText = null; pi++; }
            else if (pages[pi].opts == null) pi++;
            if (pi >= pages.Count) EndTalk();
        }

        static void Choose(int i)
        {
            var pg = pages[pi];
            chosenText = pg.opts[i];
            replyText = pg.reps[i];
            replySpeaker = pg.who;
        }

        static void EndTalk()
        {
            talking = false;
            var e = onEnd; onEnd = null;
            if (e != null) e();
        }

        static List<Page> Flavor(Npc n)
        {
            bool scared = obj >= 4;
            var l = new List<Page>();
            if (n.secondary)
            {
                string[] calm = { "Bom dia, Ursinz!", "Depois eu passo na sua barraca!", "Tá calor hoje, hein, Ursinz?", "Boa tarde, Ursinz!" };
                string[] fear = { "Que medo isso tudo, Ursinz...", "Vou trancar tudo hoje!", "Ninguém tá seguro aqui.", "Cuidado na rua, Ursinz!" };
                var arr = scared ? fear : calm;
                l.Add(Ask("Morador", arr[URandom.Range(0, arr.Length)], "Bom dia!", "Tmj!", "Passa lá na barraca!", "Pode deixar!"));
                return l;
            }
            switch (n.id)
            {
                case "juan":
                    l.Add(scared
                        ? Ask("Juan", "Ursinz... tá tudo muito estranho por aqui. Vai querer alguma coisa?", "Só uma água, por favor.", "Tá na mão. Se cuida, Ursinz.", "Nada, só passei pra ver como você tá.", "Tô inteiro. Valeu por vir.")
                        : Ask("Juan", "E aí, Ursinz! Vai querer alguma coisa?", "Uma coca gelada, por favor!", "Na mão! Ela tá geladinha.", "Nada não, só vim dar um oi.", "Beleza! Qualquer coisa me chama."));
                    break;
                case "gelado":
                    l.Add(scared
                        ? Ask("Gelado", "Tô com medo, Ursinz. Fica por perto, tá?", "Pode deixar, tô contigo.", "Valeu, amigão. Fico mais tranquilo.", "Calma, vai ficar tudo bem.", "Quero acreditar nisso...")
                        : Ask("Gelado", "Fala, Ursinz! Tá bem gelada essa coca, hein!", "Verdade, a coca tá gelada kkkkk igual você!", "Kkkkk tá me zoando é? Mas sou gelado mesmo, orgulhosamente!", "Bora tomar uma depois do expediente?", "Fechou! Eu guardo a mais gelada pra você."));
                    break;
                case "padeira":
                    l.Add(scared
                        ? Ask("Padeira", "Tranca bem a porta hoje, Ursinz. Eu tô aflita.", "Pode deixar, Padeira.", "Deus te proteja, querido!", "A senhora também, se cuida.", "Obrigada, meu bem.")
                        : Ask("Padeira", "Bom dia, Ursinz! Acabei de tirar o pão quentinho do forno!", "Que cheiro bom! Guarda um pra mim?", "O primeiro pão quentinho é seu!", "Hoje só vim dar um oi mesmo.", "A padaria é sua casa, querido!"));
                    break;
                case "seguranca":
                    l.Add(scared
                        ? Ask("Segurança", "Ninguém passa por mim sem eu ver. Mas ainda não achei o culpado.", "Confio em você.", "Vou achar, pode apostar.", "Alguém viu alguma coisa?", "Nada. Ninguém viu nada.")
                        : Ask("Segurança", "Tô de olho na rua toda, Ursinz. Aqui na Víbora ninguém mexe com a gente.", "Com você por aqui eu durmo tranquilo.", "Esse é o meu trabalho. Pode confiar!", "Não cansa de tanto rondar?", "Cansaço é coisa de quem não tem compromisso!"));
                    break;
                case "pedro":
                    l.Add(Ask("Pedro", "Ursinz! Hoje tem pelada no campinho, e o jogo passa mais tarde, tá ligado?", "Bora marcar um racha depois da pizza!", "Fechou! Quero ver se você aguenta correr atrás da bola.", "Eu prefiro vender pizza do que jogar bola.", "Kkkk, mas pizza e futebol combinam demais!"));
                    break;
                case "caramelo":
                    l.Add(scared
                        ? Ask("Caramelo", "Au au... (abaixa as orelhinhas)", "Calma, Caramelo.", "Au...", "Vem comigo, Caramelo!", "Au au!")
                        : Ask("Caramelo", "Au au!", "Quem é o cachorro mais bonito da favela?", "Au au! (balança o rabinho)", "Quer um pedaço de pizza, Caramelo?", "Au au au!"));
                    break;
                case "slap":
                    l.Add(Ask("SLAP", "POV", "Que isso, SLAP?", "POV", "Tudo bem, SLAP?", "POV"));
                    break;
                default:
                    l.Add(P(n.name, "..."));
                    break;
            }
            return l;
        }

        static void TalkTo(Npc n)
        {
            var l = new List<Page>();
            Action end = null;

            if (obj == 2 && n.id == "juan")
            {
                l.Add(P("Juan", "Ursinz! Que bom que você veio. O Gelado já foi pra casa."));
                l.Add(P("Juan", "Preciso de um favor: junta 4 caixas lá nos fundos pra mim?"));
                l.Add(Ask("Juan", "Pode fazer isso? A porta dos fundos fica atrás do balcão.", "Claro, deixa comigo!", "Valeu, Ursinz! Você é gente fina.", "Tá bom, mas depois me paga uma coca.", "Fechado! Coca gelada por minha conta."));
                end = () =>
                {
                    var g = Get("gelado"); if (g != null) Hide(g);
                    SetObj(3);
                };
            }
            else if (obj == 3 && n.id == "juan")
            {
                l.Add(P("Juan", "Já pegou as caixas? Elas estão lá nos fundos, atrás do balcão."));
            }
            else if (obj == 4 && n.id == "gelado")
            {
                l.Add(P("Gelado", "Ursinz... ninguém sabe o que aconteceu aqui. O Pedro tava bem ainda agora há pouco!"));
                l.Add(Ask("Gelado", "Isso é muito estranho...", "Quem faria isso com o Pedro?", "Eu não sei... mas tô com muito medo.", "Calma, a polícia vai descobrir.", "Tomara, Ursinz. Tomara..."));
                end = () =>
                {
                    SpawnAmb(true, true,
                        () => { if (bodyPedro != null) bodyPedro.SetActive(false); },
                        () => { ReleaseRing(); SetObj(5); Say("Já está anoitecendo. Vá dormir na sua casa.", 5f); });
                };
            }
            else if (obj == 4)
            {
                string[] r = {
                    "Que tragédia... meu Deus, que tragédia!", "Ninguém passou por mim, eu juro!",
                    "Eu... eu não vi nada, Ursinz.", "Au... (choraminga)", "Que horror...", "Chamem a ambulância!" };
                l.Add(P(n.name, n.id == "caramelo" ? "Au... au..." : r[URandom.Range(0, r.Length)]));
            }
            else if (obj == 9 && n.id == "padeira")
            {
                l.Add(P("Padeira", "Você ouviu a ambulância passando? Mais gente morta... Que Deus nos proteja!"));
                l.Add(Ask("Padeira", "Vai levar o quê hoje? Tenho farinha, queijo e calabresa fresquinhos.", "Me vê tudo isso, Padeira.", "Tá aqui, Ursinz. Leva e se cuida!", "Hoje eu volto outra hora...", "Se cuida, querido!"));
                end = () => { SetObj(10); Say("Veja as fitas da polícia e o Segurança ali na rua... Agora volte ao bar.", 6f); };
            }
            else if (obj == 10 && n.id == "gelado")
            {
                l.Add(Ask("Gelado", "Senta aí, Ursinz. Toma uma coca comigo, tá bem gelada.", "Valeu, Gelado. Tô precisando.", "Hoje o dia foi pesado mesmo...", "Não consigo beber depois de tudo isso.", "Eu também... mas vamos tentar relaxar um pouco."));
                end = ScreamBar;
            }
            else if (obj == 11 && n.id == "juan")
            {
                l.Add(P("Juan", "Eu não vi nada, Ursinz! Eu nem estava no balcão! Quatro mortes em um dia, isso é demais!"));
                l.Add(Ask("Juan", "Eu tô desesperado...", "Calma, Juan, respira.", "Eu tô tentando... mas nada disso faz sentido.", "Onde você estava, Juan?", "Eu... saí um minuto. Só um minuto!"));
                end = () =>
                {
                    var g = Get("gelado"); if (g != null) { g.hold = true; Place(g, new Vector2(13.2f, 6.2f)); }
                    SetObj(12);
                    Say("Com medo, o Gelado vai dormir na sua casa. Vá pra lá e durma.", 6f);
                };
            }
            else
            {
                l = Flavor(n);
            }

            // marca conversa do objetivo 1
            if (obj == 1)
            {
                n.talked = true;
                var prev = end;
                end = () =>
                {
                    if (prev != null) prev();
                    if (obj == 1 && TalkedCount() >= 7) { SetObj(2); Say("Você conversou com todos! Agora vá falar com o Juan.", 6f); }
                };
            }

            StartTalk(l, end);
        }

        // =====================================================================
        //  EVENTOS DA HISTÓRIA
        // =====================================================================
        static void DepositBox()
        {
            carrying = false; ShowCarried(false);
            var b = R(-12.5f + deposited * 0.6f, 13.3f + (deposited % 2) * 0.5f, 0.6f, 0.6f, C(0.65f, 0.45f, 0.22f), -60);
            deposited++;
            if (deposited >= 4) { PedroEvent(); }
        }

        static void ShowCarried(bool on)
        {
            if (on && carriedBox == null) carriedBox = R(0, 0, 0.5f, 0.5f, C(0.65f, 0.45f, 0.22f), 30);
            if (carriedBox != null) carriedBox.SetActive(on);
        }

        static void PedroEvent()
        {
            SetObj(4);
            Say("(Gritos lá fora!) Vá ver o que aconteceu na rua!", 6f);
            var ped = Get("pedro");
            if (ped != null) { ped.dead = true; Hide(ped); }
            bodyPedro = MakeBody(cRed, new Vector2(0f, 0f));

            // roda de curiosos em volta do corpo
            string[] ids = { "gelado", "juan", "padeira", "seguranca", "caramelo", "sec0", "sec1", "sec2" };
            for (int i = 0; i < ids.Length; i++)
            {
                var n = Get(ids[i]);
                if (n == null) continue;
                float ang = (Mathf.PI * 2f / ids.Length) * i;
                n.hold = true; n.mode = 0;
                Place(n, new Vector2(Mathf.Cos(ang) * 2.2f, Mathf.Sin(ang) * 1.7f));
            }
        }

        static void ReleaseRing()
        {
            foreach (var n in npcs)
            {
                if (n.dead) continue;
                n.hold = false;
                if (n.id == "gelado") { Hide(n); continue; }
                if (n.id == "seguranca") n.mode = 2;
                else if (n.secondary) n.mode = 1;
                Place(n, n.home);
            }
            if (bodyPedro != null) { UnityEngine.Object.Destroy(bodyPedro); bodyPedro = null; }
        }

        static void Sleep()
        {
            if (obj == 5)
            {
                Blackout("Ursinz dormiu... Zzz", 2.2f, () =>
                {
                    SetObj(6);
                    Say("Manhã! Hora de vender as pizzas na barraca.", 6f);
                    foreach (var n in npcs)
                    {
                        if (n.dead) continue;
                        n.hold = false; Place(n, n.home);
                    }
                    var g = Get("gelado"); if (g != null) Hide(g);
                    var s3 = Get("sec3"); var s4 = Get("sec4");
                    if (s3 != null) { s3.dead = true; Hide(s3); }
                    if (s4 != null) { s4.dead = true; Hide(s4); }
                    Try(() => PlayerControl.LocalPlayer.NetTransform.SnapTo(new Vector2(12.0f, 5.4f)));
                }, null);
            }
            else if (obj == 12)
            {
                Blackout("Ursinz e Gelado dormiram, com medo... Zzz", 2.6f, () =>
                {
                    SetObj(13);
                    NightSetup();
                }, () =>
                {
                    StartTalk(new List<Page> {
                        P("Gelado", "Ursinz! Acorda! São 3 da manhã!"),
                        P("Gelado", "A Padeira foi morta! Tem algo muito sinistro acontecendo lá fora!"),
                        P("Ursinz", "Vamos ver... mas fica perto de mim.") }, null);
                });
            }
        }

        static void NightSetup()
        {
            var g = Get("gelado"); if (g != null) { g.hold = true; Place(g, new Vector2(13.2f, 6.2f)); }
            Try(() => PlayerControl.LocalPlayer.NetTransform.SnapTo(new Vector2(12.0f, 7.4f)));
            var pad = Get("padeira"); if (pad != null) { pad.dead = true; Hide(pad); }
            var seg = Get("seguranca"); if (seg != null) { seg.dead = true; Hide(seg); }
            var padBody = MakeBody(cRose, new Vector2(1.2f, 3.0f)); if (padBody != null) extraBodies.Add(padBody);
            var juan = Get("juan");
            if (juan != null) { juan.hold = true; juan.mode = 0; Place(juan, new Vector2(3.4f, 0.5f)); }
            var st = Get("sec2");
            if (st != null) { st.dead = false; st.hold = true; st.mode = 0; Place(st, new Vector2(4.8f, 0.5f)); }
            // os outros moradores dormem
            foreach (var n in npcs) if (n.secondary && n.id != "sec2") { n.dead = true; Hide(n); }
            var cara = Get("caramelo"); if (cara != null) { cara.hold = true; Place(cara, new Vector2(-10.4f, 2.9f)); }
        }

        static void ScreamBar()
        {
            Say("(Gritos do Segurança lá fora!)", 5f);
            var seg = Get("seguranca");
            if (seg != null) { seg.dead = true; Hide(seg); }
            var b = MakeBody(cPurple, new Vector2(5f, 0.5f)); if (b != null) extraBodies.Add(b);
            var juan = Get("juan");
            if (juan != null) { juan.hold = true; Place(juan, new Vector2(6.3f, 0.9f)); }
            SetObj(11);
        }

        static void Confront()
        {
            confrontDone = true;
            var st = Get("sec2");
            if (st != null)
            {
                var p = NpcPos(st);
                st.dead = true; Hide(st);
                var b = MakeBody(cGreen, p); if (b != null) extraBodies.Add(b);
            }
            var g = Get("gelado");
            if (g != null) Place(g, LocalPos() + new Vector2(-1.2f, 0f));
            StartTalk(new List<Page> {
                P("Gelado", "Aquele é o Juan!! Ele acabou de matar alguém!"),
                P("Ursinz", "Na primeira morte eu estava nos fundos juntando as caixas... não vi o Juan sair do bar."),
                P("Gelado", "E quando mataram o Segurança, ele também não estava no balcão! Foi ele o tempo todo!"),
                P("Juan", "...Vocês não deviam ter visto isso.") },
                () =>
                {
                    SetObj(14);
                    chasing = true; chaseT = 0f; tired = false;
                    var j = Get("juan");
                    if (j != null) { j.hold = false; j.mode = 3; Try(() => j.pc.MyPhysics.Speed = JuanChaseSpeed); }
                    Say("CORRA!", 3f);
                });
        }

        static void StartRock()
        {
            rockActive = true; chasing = false; rockT = 0f;
            var j = Get("juan"); var g = Get("gelado");
            if (j != null) { j.mode = 0; j.hold = true; }
            Vector2 jp = j != null ? NpcPos(j) : LocalPos();
            Vector2 dir = (jp - LocalPos()).normalized;
            if (dir.sqrMagnitude < 0.01f) dir = Vector2.right;
            Vector2 gp = jp + dir * 4.5f;
            if (g != null) { g.hold = true; Place(g, gp); }
            rockFrom = gp;
            rockGo = R(gp.x, gp.y, 0.35f, 0.3f, C(0.45f, 0.45f, 0.48f), 30);
            Try(() => PlayerControl.LocalPlayer.MyPhysics.Speed = origSpeed);
        }

        static void UpdateRock(float dt)
        {
            if (!rockActive) return;
            rockT += dt;
            var j = Get("juan");
            Vector2 jp = j != null ? NpcPos(j) : LocalPos();
            if (rockGo != null && rockT < 0.7f)
            {
                rockGo.transform.position = Vector3.Lerp(new Vector3(rockFrom.x, rockFrom.y, 0), new Vector3(jp.x, jp.y, 0), rockT / 0.7f);
            }
            else if (rockT >= 0.7f)
            {
                rockActive = false;
                if (rockGo != null) UnityEngine.Object.Destroy(rockGo);
                if (j != null) Try(() => j.pc.transform.rotation = Quaternion.Euler(0f, 0f, 90f));
                StartTalk(new List<Page> {
                    P("Gelado", "TOMA ESSA, ASSASSINO!"),
                    P("Ursinz", "Gelado!! Você salvou a minha vida!"),
                    P("Gelado", "Eu sou gelado, mas na hora H eu esquento! Kkkk") },
                    () => { policeActive = true; policeT = 0f; tint = new Color(0, 0, 0, 0); });
            }
        }

        // =====================================================================
        //  MINIGAME DA PIZZA
        // =====================================================================
        static void StartMinigame()
        {
            mgActive = true; mgDone = 0; mgWaitNext = false; mgFeedback = null;
            mgTarget = obj == 6 ? 6 : 4;
            NextCustomer();
        }

        static void NextCustomer()
        {
            mgCust = custNames[URandom.Range(0, custNames.Length)];
            mgOrder = pizzas[URandom.Range(0, pizzas.Length)];
        }

        static void PickPizza(int i)
        {
            if (mgWaitNext) return;
            if (pizzas[i] == mgOrder)
            {
                mgDone++; served++;
                mgFeedback = "Obrigado! Aqui está sua pizza de " + mgOrder + "!";
                mgFeedbackT = 1.3f; mgWaitNext = true;
            }
            else
            {
                mgFeedback = "Opa, não era essa! Ele pediu " + mgOrder + ".";
                mgFeedbackT = 1.2f; mgWaitNext = false;
            }
        }

        static void UpdateMinigame(float dt)
        {
            if (!mgActive) return;
            if (mgFeedbackT > 0f)
            {
                mgFeedbackT -= dt;
                if (mgFeedbackT <= 0f)
                {
                    mgFeedback = null;
                    if (mgWaitNext)
                    {
                        mgWaitNext = false;
                        if (mgDone >= mgTarget) EndMinigame();
                        else NextCustomer();
                    }
                }
            }
            if (Input.GetKeyDown(KeyCode.Alpha1)) PickPizza(0);
            if (Input.GetKeyDown(KeyCode.Alpha2)) PickPizza(1);
            if (Input.GetKeyDown(KeyCode.Alpha3)) PickPizza(2);
            if (Input.GetKeyDown(KeyCode.Alpha4)) PickPizza(3);
            if (Input.GetKeyDown(KeyCode.Escape)) mgActive = false;
        }

        static void EndMinigame()
        {
            mgActive = false;
            if (obj == 6)
            {
                var g = Get("gelado");
                if (g != null) { g.hold = true; Place(g, new Vector2(6.6f, -2.6f)); }
                StartTalk(new List<Page> {
                    Ask("Gelado", "Ursinz!! Aconteceu mais um assassinato... não, dois! Dois moradores morreram e ninguém sabe quem tá fazendo isso!", "Meu Deus... será que é alguém daqui?", "Eu tô com medo, Ursinz. Vamos ficar de olho.", "Temos que avisar a polícia!", "Já avisaram. Mas ninguém viu nada...") },
                    () =>
                    {
                        var gg = Get("gelado"); if (gg != null) Hide(gg);
                        SetObj(8);
                        Say("Continue vendendo pizzas.", 4f);
                    });
            }
            else
            {
                SetObj(9);
                Say("Acabaram os ingredientes! Vá à padaria comprar mais.", 5f);
            }
        }

        // =====================================================================
        //  FADE
        // =====================================================================
        static void Blackout(string text, float hold, Action mid, Action end)
        {
            blackoutActive = true; blackoutStage = 0; blackoutT = 0f; blackoutA = 0f;
            blackoutText = text; blackoutMid = mid; blackoutEnd = end;
        }

        static void UpdateBlackout(float dt)
        {
            if (!blackoutActive) return;
            if (blackoutStage == 0)
            {
                blackoutA += dt / 1.0f;
                if (blackoutA >= 1f) { blackoutA = 1f; blackoutStage = 1; blackoutT = 0f; if (blackoutMid != null) blackoutMid(); }
            }
            else if (blackoutStage == 1)
            {
                blackoutT += dt;
                if (blackoutT > 2.2f) blackoutStage = 2;
            }
            else
            {
                blackoutA -= dt / 1.0f;
                if (blackoutA <= 0f)
                {
                    blackoutA = 0f; blackoutActive = false;
                    var e = blackoutEnd; blackoutEnd = null;
                    if (e != null) e();
                }
            }
        }

        // =====================================================================
        //  ATUALIZAÇÃO POR QUADRO
        // =====================================================================
        static Vector2 LocalPos() { return (Vector2)PlayerControl.LocalPlayer.transform.position; }

        static void HideHud()
        {
            try
            {
                var h = HudManager.Instance;
                if (h == null) return;
                if (h.ShadowQuad != null) h.ShadowQuad.gameObject.SetActive(false);
                if (h.TaskPanel != null) h.TaskPanel.gameObject.SetActive(false);
            }
            catch { }
        }

        static void UpdateNpcs(float dt, bool frozen)
        {
            foreach (var n in npcs)
            {
                if (n.pc == null) continue;
                try
                {
                    Vector2 p = NpcPos(n);
                    Vector2 v = Vector2.zero;
                    if (!n.dead && !n.hold && !frozen)
                    {
                        if (n.mode == 1)
                        {
                            if (n.wait > 0f) n.wait -= dt;
                            else
                            {
                                var d = n.tgt - p;
                                if (d.magnitude < 0.35f) { n.wait = URandom.Range(1f, 4f); n.tgt = new Vector2(URandom.Range(-18f, 18f), URandom.Range(-2f, 2.2f)); }
                                else v = d.normalized;
                            }
                        }
                        else if (n.mode == 2 && n.path != null)
                        {
                            var d = n.path[n.pi] - p;
                            if (d.magnitude < 0.35f) n.pi = (n.pi + 1) % n.path.Length;
                            else v = d.normalized;
                        }
                        else if (n.mode == 3)
                        {
                            v = (LocalPos() - p).normalized;
                        }
                    }
                    n.pc.MyPhysics.SetNormalizedVelocity(v);
                    var q = n.pc.transform.position;
                    if (Mathf.Abs(q.z - q.y / 1000f) > 0.0005f) n.pc.transform.position = new Vector3(q.x, q.y, q.y / 1000f);
                }
                catch { }
            }
        }

        static void Run(float dt)
        {
            if (root == null) { Cleanup(); return; }

            HideHud();
            bool frozen = talking || mgActive || blackoutActive || rockActive || policeActive || endPanel
                          || (amb != null && amb.locks);
            UpdateNpcs(dt, frozen);
            UpdateAmb(dt);
            UpdateBlackout(dt);
            UpdateRock(dt);

            var lp = PlayerControl.LocalPlayer;
            Try(() => lp.moveable = !frozen);

            if (carriedBox != null && carrying) carriedBox.transform.position = new Vector3(LocalPos().x, LocalPos().y + 0.8f, 0f);
            if (toastT > 0f) toastT -= dt;

            if (policeActive)
            {
                policeT += dt;
                if (policeT > 6f) { policeActive = false; endPanel = true; ended = true; }
                return;
            }

            if (talking)
            {
                if (replyText != null || pages[pi].opts == null)
                {
                    if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return)) Advance();
                }
                else
                {
                    if (Input.GetKeyDown(KeyCode.Alpha1)) Choose(0);
                    else if (Input.GetKeyDown(KeyCode.Alpha2)) Choose(1);
                }
                return;
            }
            if (mgActive) { UpdateMinigame(dt); return; }
            if (frozen) return;

            // fuga
            if (chasing)
            {
                chaseT += dt;
                var j = Get("juan");
                if (j != null)
                {
                    float dist = Vector2.Distance(LocalPos(), NpcPos(j));
                    if (!tired && chaseT >= TiredAfterSeconds)
                    {
                        tired = true;
                        Try(() => lp.MyPhysics.Speed = PlayerTiredSpeed);
                        Try(() => j.pc.MyPhysics.Speed = JuanSurgeSpeed);
                        Say("O Ursinz tá cansado... o Juan tá chegando!", 4f);
                    }
                    if ((tired && dist < 1.5f) || dist < 0.9f || chaseT > TiredAfterSeconds + 8f) StartRock();
                }
                return;
            }

            // gatilhos por proximidade
            if (obj == 9 && !ambPassDone && Vector2.Distance(LocalPos(), new Vector2(1.2f, 2.5f)) < 8f)
            {
                ambPassDone = true;
                SpawnAmb(false, false, null, null);
                Say("Uma ambulância passa correndo pela rua... provavelmente mais assassinatos.", 5f);
            }
            if (obj == 13 && !confrontDone && LocalPos().y < 2.8f && Vector2.Distance(LocalPos(), new Vector2(4f, 0.5f)) < 9f)
            {
                Confront();
                return;
            }

            // interação (tecla E)
            if (Input.GetKeyDown(KeyCode.E))
            {
                Npc nn; Spot ss;
                FindInteract(out nn, out ss);
                if (nn != null) TalkTo(nn);
                else if (ss != null) ss.act();
            }
        }

        static void FindInteract(out Npc outNpc, out Spot outSpot)
        {
            outNpc = null; outSpot = null;
            Vector2 lp = LocalPos();
            float best = 999f;
            foreach (var n in npcs)
            {
                if (n.dead || n.pc == null) continue;
                float d = Vector2.Distance(lp, NpcPos(n));
                if (d < TalkDistance && d < best) { best = d; outNpc = n; outSpot = null; }
            }
            foreach (var s in spots)
            {
                if (!s.enabled()) continue;
                float d = Vector2.Distance(lp, s.pos);
                if (d < s.r && d < best) { best = d; outSpot = s; outNpc = null; }
            }
        }

        // =====================================================================
        //  INTERFACE (IMGUI)
        // =====================================================================
        static void InitStyles()
        {
            if (sLabel != null) return;
            sLabel = new GUIStyle(GUI.skin.label);
            sLabel.wordWrap = true; sLabel.richText = true;
            sLabel.normal.textColor = Color.white;
            sBox = new GUIStyle(GUI.skin.box);
            sBtn = new GUIStyle(GUI.skin.button);
            sBtn.wordWrap = true; sBtn.alignment = TextAnchor.MiddleLeft;
            sBig = new GUIStyle(GUI.skin.label);
            sBig.alignment = TextAnchor.MiddleCenter; sBig.wordWrap = true;
            sBig.normal.textColor = Color.white; sBig.fontStyle = FontStyle.Bold;
        }

        static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, whiteTex);
            GUI.color = old;
        }

        static void Shadowed(Rect r, string text, GUIStyle st, int size)
        {
            st.fontSize = size;
            st.normal.textColor = Color.black;
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, st);
            st.normal.textColor = Color.white;
            GUI.Label(r, text, st);
        }

        public static void Gui()
        {
            if (!active || root == null || whiteTex == null) return;
            InitStyles();
            bool repaint = Event.current.type == EventType.Repaint;
            float W = Screen.width, H = Screen.height, S = H / 720f;

            if (repaint)
            {
                if (tint.a > 0.001f) Fill(new Rect(0, 0, W, H), tint);

                // placas no mundo
                var cam = Camera.main;
                if (cam != null)
                {
                    foreach (var l in labels)
                    {
                        var sp = cam.WorldToScreenPoint(new Vector3(l.pos.x, l.pos.y, 0f));
                        if (sp.z < 0f) continue;
                        float sx = sp.x, sy = H - sp.y;
                        if (sx < -200 || sx > W + 200 || sy < -50 || sy > H + 50) continue;
                        Shadowed(new Rect(sx - 150 * S, sy - 14 * S, 300 * S, 28 * S), l.text, sBig, (int)(18 * S));
                    }
                }

                // objetivo
                string ot = ObjText();
                if (ot.Length > 0 && !endPanel)
                {
                    Fill(new Rect(10 * S, 10 * S, 520 * S, 54 * S), C(0, 0, 0, 0.55f));
                    sLabel.fontSize = (int)(15 * S);
                    GUI.Label(new Rect(18 * S, 14 * S, 505 * S, 48 * S), ot, sLabel);
                }
                if (toastT > 0f && toast != null)
                {
                    Fill(new Rect(W * 0.2f, 76 * S, W * 0.6f, 44 * S), C(0, 0, 0, 0.6f));
                    sBig.fontSize = (int)(16 * S);
                    GUI.Label(new Rect(W * 0.2f, 76 * S, W * 0.6f, 44 * S), toast, sBig);
                }

                // dica de interação
                if (!talking && !mgActive && !blackoutActive && !rockActive && !policeActive && !endPanel && !chasing)
                {
                    Npc nn; Spot ss;
                    FindInteract(out nn, out ss);
                    string pr = nn != null ? "[E] Conversar com " + nn.name : (ss != null ? ss.prompt : null);
                    if (pr != null)
                    {
                        Fill(new Rect(W * 0.5f - 160 * S, H - 90 * S, 320 * S, 36 * S), C(0, 0, 0, 0.6f));
                        sBig.fontSize = (int)(17 * S);
                        GUI.Label(new Rect(W * 0.5f - 160 * S, H - 90 * S, 320 * S, 36 * S), pr, sBig);
                    }
                }

                // luzes da polícia
                if (policeActive)
                {
                    bool a = ((int)(policeT * 4f)) % 2 == 0;
                    Fill(new Rect(0, 0, W, H), a ? C(1f, 0f, 0f, 0.22f) : C(0f, 0.2f, 1f, 0.22f));
                    Fill(new Rect(W * 0.15f, H * 0.4f, W * 0.7f, 70 * S), C(0, 0, 0, 0.7f));
                    sBig.fontSize = (int)(24 * S);
                    GUI.Label(new Rect(W * 0.15f, H * 0.4f, W * 0.7f, 70 * S), "A polícia chegou e prendeu o Juan!", sBig);
                }
            }

            // caixa de diálogo
            if (talking && pages != null && pi < pages.Count)
            {
                Rect box = new Rect(W * 0.12f, H - 230 * S, W * 0.76f, 215 * S);
                if (repaint) Fill(box, C(0.05f, 0.05f, 0.08f, 0.92f));
                var pg = pages[pi];
                string who = replyText != null ? replySpeaker : pg.who;
                string say = replyText != null ? replyText : pg.text;
                sLabel.fontSize = (int)(20 * S);
                string head = "<b><color=#ffd54a>" + who + "</color></b>";
                string body = head + "\n" + say;
                if (replyText != null && chosenText != null)
                    body = "<i><color=#9ad>Ursinz: " + chosenText + "</color></i>\n" + body;
                GUI.Label(new Rect(box.x + 18 * S, box.y + 10 * S, box.width - 36 * S, 120 * S), body, sLabel);

                if (replyText == null && pg.opts != null)
                {
                    sBtn.fontSize = (int)(17 * S);
                    if (GUI.Button(new Rect(box.x + 18 * S, box.y + 128 * S, box.width - 36 * S, 36 * S), "1)  " + pg.opts[0], sBtn)) Choose(0);
                    if (GUI.Button(new Rect(box.x + 18 * S, box.y + 170 * S, box.width - 36 * S, 36 * S), "2)  " + pg.opts[1], sBtn)) Choose(1);
                }
                else
                {
                    sBtn.fontSize = (int)(16 * S);
                    if (GUI.Button(new Rect(box.xMax - 200 * S, box.y + 172 * S, 185 * S, 34 * S), "[E] Continuar", sBtn)) Advance();
                }
            }

            // minigame
            if (mgActive)
            {
                Rect box = new Rect(W * 0.25f, H * 0.12f, W * 0.5f, 360 * S);
                if (repaint) Fill(box, C(0.08f, 0.05f, 0.05f, 0.94f));
                sLabel.fontSize = (int)(20 * S);
                string cabecalho = "<b><color=#ffd54a>Pizza do Ursinz</color></b>  (" + mgDone + "/" + mgTarget + ")";
                GUI.Label(new Rect(box.x + 18 * S, box.y + 10 * S, box.width - 36 * S, 36 * S), cabecalho, sLabel);
                string fala = mgCust + ": \"" + string.Format(orderPhrases[(mgDone + served) % orderPhrases.Length], mgOrder) + "\"";
                GUI.Label(new Rect(box.x + 18 * S, box.y + 56 * S, box.width - 36 * S, 80 * S), fala, sLabel);
                sBtn.fontSize = (int)(18 * S);
                for (int i = 0; i < 4; i++)
                {
                    if (GUI.Button(new Rect(box.x + 18 * S, box.y + 140 * S + i * 44 * S, box.width - 36 * S, 38 * S), (i + 1) + ")  " + pizzas[i], sBtn)) PickPizza(i);
                }
                if (mgFeedback != null)
                    GUI.Label(new Rect(box.x + 18 * S, box.y + 322 * S, box.width - 36 * S, 34 * S), "<color=#aef>" + mgFeedback + "</color>", sLabel);
            }

            // apagão
            if (blackoutActive && repaint)
            {
                Fill(new Rect(0, 0, W, H), C(0, 0, 0, blackoutA));
                if (blackoutStage == 1)
                {
                    sBig.fontSize = (int)(26 * S);
                    GUI.Label(new Rect(0, 0, W, H), blackoutText, sBig);
                }
            }

            // tela final
            if (endPanel)
            {
                Rect box = new Rect(W * 0.2f, H * 0.3f, W * 0.6f, 240 * S);
                Fill(box, C(0, 0, 0, 0.92f));
                sBig.fontSize = (int)(34 * S);
                GUI.Label(new Rect(box.x, box.y + 20 * S, box.width, 70 * S), "FIM", sBig);
                sBig.fontSize = (int)(18 * S);
                GUI.Label(new Rect(box.x + 20 * S, box.y + 95 * S, box.width - 40 * S, 70 * S),
                    "A favela Víbora voltou à paz. Obrigado por jogar!", sBig);
                sBtn.fontSize = (int)(17 * S);
                sBtn.alignment = TextAnchor.MiddleCenter;
                if (GUI.Button(new Rect(box.x + box.width * 0.5f - 130 * S, box.y + 175 * S, 260 * S, 40 * S), "Continuar passeando", sBtn))
                {
                    endPanel = false;
                    var j = Get("juan"); if (j != null) { j.hold = true; }
                    var g = Get("gelado"); if (g != null) g.hold = false;
                    SetObj(0);
                }
                sBtn.alignment = TextAnchor.MiddleLeft;
            }
        }
    }
}
