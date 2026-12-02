using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WreckingBall.Prototype
{
    [System.Serializable]
    internal sealed class PrototypeVisualAssets
    {
        [SerializeField] private Material _solidMaterial;
        [SerializeField] private Material _glowMaterial;
        [SerializeField] private Material _sparkMaterial;
        [SerializeField] private Material _ringMaterial;
        [SerializeField] private Mesh _cube;
        [SerializeField] private Mesh _sphere;
        [SerializeField] private Mesh _cylinder;

        internal Material Solid => _solidMaterial;
        internal Material Glow => _glowMaterial;
        internal Material Sparks => _sparkMaterial;
        internal Material Ring => _ringMaterial;
        internal Mesh Cube => _cube;
        internal Mesh Sphere => _sphere;
        internal Mesh Cylinder => _cylinder;
        internal bool Ready => Solid != null && Glow != null && Sparks != null && Ring != null && Cube != null && Sphere != null && Cylinder != null;
    }

    internal sealed class PrototypeArenaView
    {
        private sealed class BotView
        {
            internal Transform Root;
            internal Transform Warning;
            internal LineRenderer Pulse;
            internal Renderer Eye;
        }

        private readonly PrototypeVisualAssets ASSETS;
        private readonly Dictionary<PrototypeArenaSimulation.Bot, BotView> BOT_VIEWS = new();
        private readonly List<PrototypeArenaSimulation.Bot> REMOVED_BOTS = new();
        private readonly List<Renderer> SCRAP_VIEWS = new();
        private readonly List<Material> MATERIALS = new();
        private readonly Transform[] LINKS = new Transform[10];
        private readonly Transform ROOT;
        private readonly Transform VEHICLE;
        private readonly Transform BALL;
        private readonly Renderer BALL_BAND;
        private readonly Renderer VEHICLE_LIGHT;
        private readonly Transform VEHICLE_SHADOW;
        private readonly Transform BALL_SHADOW;
        private readonly ParticleSystem SPARKS;
        private readonly LineRenderer SHOCKWAVE;
        private readonly AudioSource AUDIO;
        private readonly AudioClip HIT_CLIP;
        private readonly AudioClip BREAK_CLIP;
        private readonly AudioClip SCRAP_CLIP;
        private readonly AudioClip DAMAGE_CLIP;
        private readonly Camera CAMERA;
        private readonly Material STEEL;
        private readonly Material STEEL_LIGHT;
        private readonly Material INK;
        private readonly Material SHADOW;
        private readonly Material FLARE;
        private readonly Material POWER;
        private readonly Material CYCLONE_GLOW;
        private readonly Material SALVAGE;
        private readonly Material SCOUT;
        private readonly Material SWARM;
        private readonly Material CHARGER;
        private readonly Material ELITE;
        private readonly Material BOSS;
        private readonly Material CRATE;
        private readonly Material WARNING;
        private readonly Material RED_LIGHT;
        private readonly Transform GATE;
        private readonly Renderer EXIT_SIGNAL;
        private Vector2 _previousBall;
        private float _impactTime;
        private float _impactStrength;
        private float _shockwaveTime;
        private float _shockwaveRadius;
        private bool _initialized;
        private const float SHOCKWAVE_DURATION = 0.34f;

        internal PrototypeArenaView(Transform parentTrans, PrototypeVisualAssets assets)
        {
            ASSETS = assets;
            ROOT = new GameObject("Foundry").transform;
            ROOT.SetParent(parentTrans, false);
            STEEL = CreateMaterial("Gunmetal", 0x26323c, 0.48f);
            STEEL_LIGHT = CreateMaterial("Machined steel", 0x647683, 0.64f);
            INK = CreateMaterial("Rubber", 0x171d25);
            SHADOW = CreateMaterial("Ground contact", 0x161e25);
            FLARE = CreateMaterial("Signal amber", 0xffb648, 0.45f, 0.55f);
            POWER = CreateMaterial("Boost cyan", 0x61efe9, 0.46f, 1.55f);
            CYCLONE_GLOW = CreateMaterial("Cyclone violet", 0xcda3ff, 0.4f, 1.65f);
            SALVAGE = CreateMaterial("Salvage green", 0xaaf853, 0.46f, 0.62f);
            SCOUT = CreateMaterial("Scout red", 0xc84336, 0.48f);
            SWARM = CreateMaterial("Swarm orange", 0xe77e31, 0.37f);
            CHARGER = CreateMaterial("Charger violet", 0x8258ab, 0.5f);
            ELITE = CreateMaterial("Elite armor", 0xca545a, 0.6f);
            BOSS = CreateMaterial("Crusher shell", 0x6e5952, 0.61f);
            CRATE = CreateMaterial("Supply case", 0x997541, 0.26f);
            RED_LIGHT = CreateMaterial("Enemy optics", 0xff5554, 0.3f, 0.87f);
            WARNING = CreateMaterial("Charge warning", 0xff5737, 0.16f, 0.68f);

            CAMERA = BuildCamera();
            BuildArena();
            (GATE, EXIT_SIGNAL) = BuildExit();
            VEHICLE_SHADOW = GroundMark("Vehicle shadow", 1.6f);
            BALL_SHADOW = GroundMark("Ball shadow", 1.48f);
            VEHICLE = BuildVehicle();
            VEHICLE_LIGHT = Part("Status light", PrimitiveType.Cube, VEHICLE, new Vector3(0f, 0.74f, 0.26f), new Vector3(0.31f, 0.045f, 0.09f), FLARE).GetComponent<Renderer>();

            BALL = Group("Wrecking ball", ROOT);
            Part("Forged head", PrimitiveType.Sphere, BALL, Vector3.zero, Vector3.one * 1.3f, STEEL);
            BALL_BAND = Part("Impact band", PrimitiveType.Cylinder, BALL, Vector3.zero, new Vector3(1.28f, 0.09f, 1.28f), FLARE).GetComponent<Renderer>();
            Part("Inlaid cap", PrimitiveType.Cylinder, BALL, new Vector3(0f, 0.56f, 0f), new Vector3(0.57f, 0.085f, 0.57f), STEEL_LIGHT);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4f;
                Part("Impact tooth", PrimitiveType.Sphere, BALL, new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 0.61f, Vector3.one * 0.20f, STEEL_LIGHT);
            }
            for (int i = 0; i < LINKS.Length; i++)
            {
                LINKS[i] = Part("Chain link", PrimitiveType.Cube, ROOT, Vector3.zero, Vector3.one, i % 2 == 0 ? STEEL_LIGHT : STEEL);
            }

            SPARKS = BuildSparks();
            SHOCKWAVE = BuildRing("Earthshaker shockwave", ROOT);
            AUDIO = ROOT.gameObject.AddComponent<AudioSource>();
            AUDIO.playOnAwake = false;
            AUDIO.spatialBlend = 0f;
            HIT_CLIP = MakeSound("Metal impact", 0.18f, 180f, 367f, 0.54f);
            BREAK_CLIP = MakeSound("Robot break", 0.16f, 110f, 257f, 0.73f);
            SCRAP_CLIP = MakeSound("Salvage pickup", 0.09f, 660f, 1120f, 0.03f);
            DAMAGE_CLIP = MakeSound("Chassis alarm", 0.24f, 125f, 293f, 0.34f);
        }

        internal void Reset()
        {
            _initialized = false;
            _impactTime = 0f;
            _shockwaveTime = 0f;
            SHOCKWAVE.enabled = false;
            SPARKS.Clear();
            AUDIO.Stop();
        }

        internal void Draw(PrototypeArenaSimulation session, float delta)
        {
            Vector2 position = session.VehiclePosition;
            VEHICLE.localPosition = World(position);
            Face(VEHICLE, session.Facing);
            VEHICLE_SHADOW.localPosition = World(position, 0.016f);
            VEHICLE_LIGHT.sharedMaterial = session.Invulnerability > 0f && Mathf.Repeat(session.Invulnerability, 0.21f) < 0.105f ? RED_LIGHT : session.Boosting ? POWER : FLARE;

            Vector2 ball = session.BallPosition;
            const float ballRadius = PrototypeArenaSimulation.BALL_RADIUS;
            BALL.localPosition = World(ball, ballRadius);
            BALL_SHADOW.localPosition = World(ball, 0.015f);
            Vector3 travel = World(ball - _previousBall);
            if (_initialized && travel.sqrMagnitude > 0.000001f)
            {
                float spin = travel.magnitude / ballRadius * Mathf.Rad2Deg;
                BALL.localRotation = Quaternion.AngleAxis(spin, Vector3.Cross(Vector3.up, travel)) * BALL.localRotation;
            }
            else if (!_initialized)
            {
                BALL.localRotation = Quaternion.identity;
            }
            _previousBall = ball;
            _initialized = true;
            bool overdrive = session.BallVelocity.sqrMagnitude >= PrototypeArenaSimulation.OVERDRIVE_SPEED * PrototypeArenaSimulation.OVERDRIVE_SPEED;
            BALL_BAND.sharedMaterial = session.CycloneCharge >= 0.55f ? CYCLONE_GLOW : overdrive ? POWER : FLARE;
            DrawLinks(session.Anchor, ball, ballRadius, PrototypeArenaSimulation.TETHER_LENGTH);
            DrawBots(session.Bots);
            DrawScrap(session.Scrap, session.Time);
            DrawShockwave(delta);
            DrawExit(session);

            _impactTime = Mathf.Max(0f, _impactTime - delta);
            float shake = _impactTime * _impactStrength * 0.48f;
            CAMERA.transform.localPosition = new Vector3(Mathf.Sin(_impactTime * 97f) * shake, 24f + Mathf.Cos(_impactTime * 67f) * shake, -18f);
            CAMERA.orthographicSize = Mathf.Max(12.2f, 19.4f / Mathf.Max(CAMERA.aspect, 0.1f));
        }

        internal void ShowHit(Vector2 position, float strength, bool overdrive)
        {
            Emit(position, overdrive ? 28 : Mathf.RoundToInt(5 + strength * 10f), overdrive ? ColorFor(0x8dfff1) : ColorFor(0xffbc63));
            if (strength > 0.42f && _impactTime < 0.13f)
            {
                _impactTime = overdrive ? 0.22f : 0.15f;
                _impactStrength = strength;
                AUDIO.PlayOneShot(HIT_CLIP, 0.18f + strength * 0.35f);
            }
        }

        internal void ShowShockwave(Vector2 position, float radius)
        {
            _shockwaveTime = SHOCKWAVE_DURATION;
            _shockwaveRadius = radius;
            SHOCKWAVE.transform.localPosition = World(position, 0.07f);
            SHOCKWAVE.enabled = true;
            Emit(position, 28, ColorFor(0xffd088));
        }

        internal void ShowDestruction(Vector2 position, BOT_KIND kind)
        {
            int particles = kind == BOT_KIND.BOSS ? 46 : kind == BOT_KIND.ELITE ? 28 : kind == BOT_KIND.SWARM ? 8 : 15;
            uint color = kind == BOT_KIND.CHARGER ? 0xe492ffu : kind == BOT_KIND.CRATE ? 0xf4cd88u : 0xe25631u;
            Emit(position, particles, ColorFor(color));
            AUDIO.PlayOneShot(BREAK_CLIP, kind == BOT_KIND.BOSS ? 0.55f : kind == BOT_KIND.SWARM ? 0.17f : 0.31f);
        }

        internal void PlayPickup()
        {
            AUDIO.PlayOneShot(SCRAP_CLIP, 0.26f);
        }

        internal void ShowPlayerHit()
        {
            _impactTime = 0.22f;
            _impactStrength = 1.35f;
            AUDIO.PlayOneShot(DAMAGE_CLIP, 0.49f);
        }

        internal void Dispose()
        {
            foreach (Material material in MATERIALS)
            {
                Object.Destroy(material);
            }
            Object.Destroy(HIT_CLIP);
            Object.Destroy(BREAK_CLIP);
            Object.Destroy(SCRAP_CLIP);
            Object.Destroy(DAMAGE_CLIP);
        }

        private Camera BuildCamera()
        {
            Transform cameraTrans = Group("Arena camera", ROOT);
            cameraTrans.localRotation = Quaternion.Euler(53.13f, 0f, 0f);
            Camera arenaCamera = cameraTrans.gameObject.AddComponent<Camera>();
            cameraTrans.gameObject.AddComponent<AudioListener>();
            arenaCamera.orthographic = true;
            arenaCamera.clearFlags = CameraClearFlags.SolidColor;
            arenaCamera.backgroundColor = ColorFor(0x10171e);
            arenaCamera.farClipPlane = 100f;
            Light key = Group("Overhead key", ROOT).gameObject.AddComponent<Light>();
            key.type = LightType.Directional;
            key.transform.localRotation = Quaternion.Euler(54f, -35f, 0f);
            key.color = ColorFor(0xffe4cc);
            key.intensity = 1.45f;
            Light fill = Group("Cool fill", ROOT).gameObject.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.transform.localRotation = Quaternion.Euler(38f, 144f, 0f);
            fill.color = ColorFor(0x9fcaff);
            fill.intensity = 0.78f;
            return arenaCamera;
        }

        private void BuildArena()
        {
            Material slab = CreateMaterial("Foundry slab", 0x303b45, 0.23f);
            Material plateA = CreateMaterial("Floor plate A", 0x384853, 0.26f);
            Material plateB = CreateMaterial("Floor plate B", 0x3c4a55, 0.26f);
            Material stripe = CreateMaterial("Boundary paint", 0xc09045, 0.1f);
            Material perimeter = CreateMaterial("Perimeter housing", 0x1d2730, 0.35f);
            Transform floorTrans = Group("Floor plates and barriers", ROOT);
            Part("Slab", PrimitiveType.Cube, floorTrans, new Vector3(0f, -0.27f, 0f), new Vector3(33.6f, 0.46f, 21.6f), slab);
            for (int x = 0; x < 8; x++)
            {
                for (int z = 0; z < 5; z++)
                {
                    Vector3 point = new Vector3(-14f + x * 4f, -0.073f, -8f + z * 4f);
                    Part("Plate", PrimitiveType.Cube, floorTrans, point, new Vector3(3.974f, 0.146f, 3.974f), (x + z) % 3 == 0 ? plateA : plateB);
                }
            }
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Part("End bumper", PrimitiveType.Cube, floorTrans, new Vector3(0f, 0.27f, 10.26f * sign), new Vector3(32f, 0.54f, 0.53f), perimeter);
                Part("End marking", PrimitiveType.Cube, floorTrans, new Vector3(0f, 0.008f, 9.55f * sign), new Vector3(31f, 0.016f, 0.063f), stripe);
                Part("Exit side bumper", PrimitiveType.Cube, floorTrans, new Vector3(16.26f, 0.32f, sign * 6.135f), new Vector3(0.53f, 0.64f, 8.27f), perimeter);
                Part("Exit side marking", PrimitiveType.Cube, floorTrans, new Vector3(15.54f, 0.008f, sign * 5.88f), new Vector3(0.063f, 0.016f, 7.7f), stripe);
                for (int i = -3; i <= 3; i++)
                {
                    Part("Bumper marker", PrimitiveType.Cube, floorTrans, new Vector3(i * 4.6f, 0.55f, 10.26f * sign), new Vector3(1.04f, 0.048f, 0.24f), stripe);
                }
                for (int i = -2; i <= 2; i++)
                {
                    if (sign < 0 || i != 0)
                    {
                        Part("Bumper marker", PrimitiveType.Cube, floorTrans, new Vector3(16.26f * sign, 0.652f, i * 3.7f), new Vector3(0.24f, 0.048f, 1.04f), stripe);
                    }
                }
            }
            Part("West bumper", PrimitiveType.Cube, floorTrans, new Vector3(-16.26f, 0.32f, 0f), new Vector3(0.53f, 0.64f, 20.54f), perimeter);
            Part("West marking", PrimitiveType.Cube, floorTrans, new Vector3(-15.54f, 0.008f, 0f), new Vector3(0.063f, 0.016f, 19.5f), stripe);
        }

        private (Transform Gate, Renderer Signal) BuildExit()
        {
            Transform exitTrans = Group("Extraction corridor", ROOT);
            Part("Exit deck", PrimitiveType.Cube, exitTrans, new Vector3(17.25f, -0.11f, 0f), new Vector3(3.5f, 0.218f, 4f), STEEL);
            for (int side = -1; side <= 1; side += 2)
            {
                Part("Guide rail", PrimitiveType.Cube, exitTrans, new Vector3(16.7f, 0.12f, 1.92f * side), new Vector3(3.63f, 0.24f, 0.1f), FLARE);
                Part("Gate post", PrimitiveType.Cube, exitTrans, new Vector3(16.23f, 0.88f, 2f * side), new Vector3(0.42f, 1.76f, 0.34f), STEEL_LIGHT);
                Part("Approach marking", PrimitiveType.Cube, exitTrans, new Vector3(13.65f, 0.016f, 1.9f * side), new Vector3(5.1f, 0.023f, 0.08f), STEEL_LIGHT);
            }
            Part("Gantry", PrimitiveType.Cube, exitTrans, new Vector3(16.23f, 1.81f, 0f), new Vector3(0.43f, 0.14f, 4.28f), STEEL_LIGHT);
            Transform gateTrans = Part("Shutter", PrimitiveType.Cube, exitTrans, new Vector3(16.23f, 0.69f, 0f), new Vector3(0.28f, 1.37f, 3.83f), FLARE);
            Vector3 terminal = World(PrototypeArenaSimulation.EXIT_TERMINAL + Vector2.up * 1.04f);
            Part("Exit terminal", PrimitiveType.Cube, exitTrans, terminal + Vector3.up * 0.45f, new Vector3(0.5f, 0.9f, 0.53f), STEEL);
            Renderer signal = Part("Exit terminal signal", PrimitiveType.Cube, exitTrans, terminal + Vector3.up * 0.94f, new Vector3(0.49f, 0.15f, 0.46f), RED_LIGHT).GetComponent<Renderer>();
            return (gateTrans, signal);
        }

        private void DrawExit(PrototypeArenaSimulation session)
        {
            GATE.gameObject.SetActive(!session.ExitOpen);
            if (session.ExitOpen || (session.ExitCalled && Mathf.Repeat(session.Time, 0.4f) < 0.21f))
            {
                EXIT_SIGNAL.sharedMaterial = SALVAGE;
            }
            else
            {
                EXIT_SIGNAL.sharedMaterial = session.Time >= PrototypeArenaSimulation.EXTRACTION_AT ? FLARE : RED_LIGHT;
            }
        }

        private Transform BuildVehicle()
        {
            Transform vehicleTrans = Group("Demolition rover", ROOT);
            Material safety = CreateMaterial("Construction yellow", 0xdca84c, 0.5f);
            Part("Chassis", PrimitiveType.Cube, vehicleTrans, new Vector3(0f, 0.35f, 0f), new Vector3(0.92f, 0.39f, 1.43f), STEEL);
            Part("Safety shell", PrimitiveType.Cube, vehicleTrans, new Vector3(0f, 0.57f, 0.01f), new Vector3(0.86f, 0.27f, 1.09f), safety);
            Part("Forward plate", PrimitiveType.Cube, vehicleTrans, new Vector3(0f, 0.33f, 0.73f), new Vector3(1.05f, 0.2f, 0.13f), STEEL_LIGHT);
            Part("Windshield", PrimitiveType.Cube, vehicleTrans, new Vector3(0f, 0.69f, 0.05f), new Vector3(0.55f, 0.10f, 0.61f), INK);
            Part("Rear hitch", PrimitiveType.Cube, vehicleTrans, new Vector3(0f, 0.37f, -0.77f), new Vector3(0.4f, 0.24f, 0.29f), STEEL_LIGHT);
            for (int x = -1; x <= 1; x += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    Transform wheelTrans = Part("Tire", PrimitiveType.Cylinder, vehicleTrans, new Vector3(x * 0.55f, 0.255f, z * 0.49f), new Vector3(0.48f, 0.13f, 0.48f), INK);
                    wheelTrans.localRotation = Quaternion.Euler(0f, 0f, 90f);
                }
                Part("Headlamp", PrimitiveType.Cube, vehicleTrans, new Vector3(x * 0.29f, 0.43f, 0.798f), new Vector3(0.18f, 0.086f, 0.04f), POWER);
            }
            return vehicleTrans;
        }

        private void DrawLinks(Vector2 anchor, Vector2 ball, float ballRadius, float tetherLength)
        {
            Vector2 offset = ball - anchor;
            float distance = offset.magnitude;
            Vector3 head = World(anchor, 0.4f);
            Vector3 tail = World(ball - offset.normalized * Mathf.Min(ballRadius * 0.86f, distance), ballRadius * 0.83f);
            float slack = Mathf.Clamp01(1f - distance / tetherLength);
            Vector3 last = head;
            for (int i = 0; i < LINKS.Length; i++)
            {
                float t = (i + 1f) / LINKS.Length;
                Vector3 next = Vector3.Lerp(head, tail, t);
                next.y -= Mathf.Sin(t * Mathf.PI) * slack * 0.29f;
                Vector3 segment = next - last;
                Transform linkTrans = LINKS[i];
                linkTrans.localPosition = (last + next) * 0.5f;
                if (segment.sqrMagnitude > 0.000001f)
                {
                    linkTrans.localRotation = Quaternion.LookRotation(segment) * Quaternion.Euler(0f, 0f, i % 2 * 90f);
                }
                linkTrans.localScale = new Vector3(0.13f, 0.068f, Mathf.Max(0.09f, segment.magnitude * 0.92f));
                last = next;
            }
        }

        private LineRenderer BuildRing(string ringName, Transform parentTrans)
        {
            LineRenderer ring = Group(ringName, parentTrans).gameObject.AddComponent<LineRenderer>();
            ring.sharedMaterial = ASSETS.Ring;
            ring.positionCount = 40;
            ring.loop = true;
            ring.useWorldSpace = false;
            ring.alignment = LineAlignment.TransformZ;
            ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ring.shadowCastingMode = ShadowCastingMode.Off;
            ring.receiveShadows = false;
            ring.enabled = false;
            return ring;
        }

        private void DrawShockwave(float delta)
        {
            if (_shockwaveTime <= 0f)
            {
                return;
            }

            _shockwaveTime = Mathf.Max(0f, _shockwaveTime - delta);
            SHOCKWAVE.enabled = _shockwaveTime > 0f;
            float remaining = _shockwaveTime / SHOCKWAVE_DURATION;
            float radius = Mathf.Lerp(0.35f, _shockwaveRadius, 1f - remaining * remaining);
            DrawRing(SHOCKWAVE, radius, 0.04f + remaining * 0.13f);
        }

        private static void DrawRing(LineRenderer ring, float radius, float width)
        {
            ring.widthMultiplier = width;
            for (int index = 0; index < ring.positionCount; index++)
            {
                float angle = index * Mathf.PI * 2f / ring.positionCount;
                ring.SetPosition(index, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius);
            }
        }

        private void DrawBots(IReadOnlyList<PrototypeArenaSimulation.Bot> bots)
        {
            foreach (var bot in bots)
            {
                if (!BOT_VIEWS.TryGetValue(bot, out BotView view))
                {
                    view = BuildBot(bot);
                    BOT_VIEWS.Add(bot, view);
                }
                view.Root.localPosition = World(bot.Position);
                Face(view.Root, bot.Alive ? bot.Facing : bot.Knockback);
                view.Root.localScale = bot.Alive ? Vector3.one : new Vector3(1f, Mathf.Lerp(0.22f, 0.68f, bot.DebrisTime / 0.55f), 1f);
                view.Eye.sharedMaterial = bot.Alive ? bot.Kind == BOT_KIND.CRATE ? STEEL_LIGHT : bot.Recovery > 0f ? POWER : RED_LIGHT : INK;
                if (view.Warning != null)
                {
                    view.Warning.gameObject.SetActive(bot.Alive && bot.ChargeWindup > 0f);
                    if (bot.ChargeWindup > 0f)
                    {
                        float maximum = bot.Kind == BOT_KIND.BOSS ? 10.1f : bot.Kind == BOT_KIND.ELITE ? 9.6f : 7.6f;
                        float range = ChargeMarkerLength(bot.Position, bot.ChargeDirection, maximum);
                        view.Warning.localPosition = new Vector3(0f, 0.022f, range * 0.5f);
                        view.Warning.localScale = new Vector3(bot.Kind == BOT_KIND.BOSS ? 0.43f : 0.22f, 0.03f, range);
                    }
                }
                if (view.Pulse != null)
                {
                    view.Pulse.enabled = bot.Alive && bot.PulseWindup > 0f;
                    if (view.Pulse.enabled)
                    {
                        DrawRing(view.Pulse, PrototypeArenaSimulation.BOSS_PULSE_RADIUS, 0.09f + (0.8f - bot.PulseWindup) * 0.16f);
                    }
                }
            }

            REMOVED_BOTS.Clear();
            foreach (var entry in BOT_VIEWS)
            {
                bool remains = false;
                foreach (var bot in bots)
                {
                    if (bot == entry.Key)
                    {
                        remains = true;
                        break;
                    }
                }
                if (!remains)
                {
                    REMOVED_BOTS.Add(entry.Key);
                }
            }
            foreach (var bot in REMOVED_BOTS)
            {
                Object.Destroy(BOT_VIEWS[bot].Root.gameObject);
                BOT_VIEWS.Remove(bot);
            }
        }

        private static float ChargeMarkerLength(Vector2 pos, Vector2 direction, float maximum)
        {
            float span = maximum;
            if (Mathf.Abs(direction.x) > 0.001f)
            {
                span = Mathf.Min(span, (Mathf.Sign(direction.x) * 15.91f - pos.x) / direction.x);
            }
            if (Mathf.Abs(direction.y) > 0.001f)
            {
                span = Mathf.Min(span, (Mathf.Sign(direction.y) * 9.91f - pos.y) / direction.y);
            }
            return Mathf.Max(0f, span);
        }

        private BotView BuildBot(PrototypeArenaSimulation.Bot bot)
        {
            bool small = bot.Kind == BOT_KIND.SWARM;
            bool boss = bot.Kind == BOT_KIND.BOSS;
            bool heavy = bot.Kind == BOT_KIND.CHARGER || bot.Kind == BOT_KIND.ELITE || boss;
            float size = bot.Radius * 2f;
            Transform botTrans = Group(bot.Kind.ToString(), ROOT);
            Part("Ground contact", PrimitiveType.Cylinder, botTrans, Vector3.up * 0.018f, new Vector3(size * 1.22f, 0.01f, size * 1.22f), SHADOW);
            if (bot.Kind == BOT_KIND.CRATE)
            {
                Part("Case", PrimitiveType.Cube, botTrans, Vector3.up * 0.34f, new Vector3(1.08f, 0.68f, 1.08f), CRATE);
                Renderer band = Part("Case band", PrimitiveType.Cube, botTrans, Vector3.up * 0.688f, new Vector3(1.12f, 0.084f, 0.24f), STEEL_LIGHT).GetComponent<Renderer>();
                return new BotView { Root = botTrans, Eye = band };
            }

            Material armor = bot.Kind switch
            {
                BOT_KIND.SWARM => SWARM,
                BOT_KIND.CHARGER => CHARGER,
                BOT_KIND.ELITE => ELITE,
                BOT_KIND.BOSS => BOSS,
                _ => SCOUT
            };
            Part("Treads", PrimitiveType.Cube, botTrans, new Vector3(0f, size * 0.22f, 0f), new Vector3(size * 0.87f, size * 0.36f, size * 0.93f), INK);
            Vector3 shellSize = new(size * 0.91f, size * (heavy ? 0.6f : 0.49f), size * 0.94f);
            Part("Shell", small ? PrimitiveType.Sphere : PrimitiveType.Cube, botTrans, new Vector3(0f, size * 0.5f, 0f), shellSize, armor);
            Transform eyeTrans = Part("Optic", PrimitiveType.Cube, botTrans, new Vector3(0f, size * 0.56f, size * 0.475f), new Vector3(size * 0.49f, 0.075f, 0.05f), RED_LIGHT);
            Transform warningTrans = null;
            LineRenderer pulse = null;
            if (heavy)
            {
                Part("Reinforced ram", PrimitiveType.Cube, botTrans, new Vector3(0f, size * 0.28f, size * 0.48f), new Vector3(size, 0.23f, 0.27f), STEEL_LIGHT);
                warningTrans = Part("Charge warning", PrimitiveType.Cube, botTrans, Vector3.zero, Vector3.one, WARNING);
                warningTrans.gameObject.SetActive(false);
            }
            if (boss)
            {
                Part("Cab", PrimitiveType.Cube, botTrans, new Vector3(0f, 2.28f, -0.33f), new Vector3(1.38f, 0.62f, 1.43f), FLARE);
                Part("Crusher arm", PrimitiveType.Cube, botTrans, new Vector3(0f, 1.44f, 1.2f), new Vector3(1.71f, 0.49f, 1.48f), STEEL_LIGHT);
                pulse = BuildRing("Boss slam warning", botTrans);
                pulse.transform.localPosition = Vector3.up * 0.067f;
            }
            return new BotView { Root = botTrans, Eye = eyeTrans.GetComponent<Renderer>(), Warning = warningTrans, Pulse = pulse };
        }

        private void DrawScrap(IReadOnlyList<PrototypeArenaSimulation.ScrapPiece> pieces, float time)
        {
            while (SCRAP_VIEWS.Count < pieces.Count)
            {
                SCRAP_VIEWS.Add(Part("Pickup", PrimitiveType.Cube, ROOT, Vector3.zero, Vector3.one, SALVAGE).GetComponent<Renderer>());
            }
            for (int index = 0; index < SCRAP_VIEWS.Count; index++)
            {
                Renderer pieceRenderer = SCRAP_VIEWS[index];
                Transform pieceTrans = pieceRenderer.transform;
                pieceTrans.gameObject.SetActive(index < pieces.Count);
                if (index >= pieces.Count)
                {
                    continue;
                }
                var piece = pieces[index];
                pieceRenderer.sharedMaterial = piece.IsRepair ? POWER : SALVAGE;
                pieceTrans.localPosition = World(piece.Position, 0.22f + Mathf.Sin(time * 4f + index * 0.65f) * 0.062f);
                pieceTrans.localRotation = Quaternion.Euler(24f, time * 130f + index * 41f, 29f);
                pieceTrans.localScale = piece.IsRepair ? new Vector3(0.42f, 0.2f, 0.42f) : Vector3.one * (0.24f + Mathf.Min(0.17f, piece.Value * 0.027f));
            }
        }

        private ParticleSystem BuildSparks()
        {
            ParticleSystem sparks = Group("Impact sparks", ROOT).gameObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = sparks.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.11f, 0.39f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 5.7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.16f);
            main.gravityModifier = 1.4f;
            main.maxParticles = 280;
            ParticleSystem.EmissionModule emission = sparks.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.13f;
            ParticleSystemRenderer renderer = sparks.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = ASSETS.Sparks;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 1.65f;
            sparks.Play();
            return sparks;
        }

        private void Emit(Vector2 position, int count, Color color)
        {
            ParticleSystem.EmitParams parameters = new() { position = World(position, 0.57f), startColor = color, applyShapeToPosition = true };
            SPARKS.Emit(parameters, count);
        }

        private static AudioClip MakeSound(string soundName, float duration, float lowFrequency, float highFrequency, float grit)
        {
            const int sampleRate = 22050;
            int length = Mathf.CeilToInt(duration * sampleRate);
            float[] samples = new float[length];
            System.Random random = new((int)highFrequency);
            for (int i = 0; i < length; i++)
            {
                float time = i / (float)sampleRate;
                float envelope = Mathf.Min(time * 490f, 1f) * Mathf.Exp(-7f * time / duration);
                float tones = Mathf.Sin(time * lowFrequency * Mathf.PI * 2f) * 0.56f + Mathf.Sin(time * highFrequency * Mathf.PI * 2f) * 0.32f;
                float noise = (float)random.NextDouble() * 2f - 1f;
                samples[i] = (tones * (1f - grit * 0.77f) + noise * grit) * envelope * 0.7f;
            }
            AudioClip clip = AudioClip.Create(soundName, length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private Transform Part(string partName, PrimitiveType shape, Transform parentTrans, Vector3 position, Vector3 size, Material material)
        {
            Mesh mesh = shape switch
            {
                PrimitiveType.Cylinder => ASSETS.Cylinder,
                PrimitiveType.Sphere => ASSETS.Sphere,
                _ => ASSETS.Cube
            };
            Transform partTrans = Group(partName, parentTrans);
            partTrans.localPosition = position;
            partTrans.localScale = size;
            partTrans.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = partTrans.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return partTrans;
        }

        private Material CreateMaterial(string materialName, uint rgb, float smoothness = 0.3f, float emission = 0f)
        {
            Material material = new(emission > 0f ? ASSETS.Glow : ASSETS.Solid) { name = materialName };
            Color color = ColorFor(rgb);
            material.color = color;
            material.SetFloat("_Smoothness", smoothness);
            if (emission > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * emission);
            }
            MATERIALS.Add(material);
            return material;
        }

        private Transform GroundMark(string markName, float width)
        {
            return Part(markName, PrimitiveType.Cylinder, ROOT, Vector3.zero, new Vector3(width, 0.009f, width), SHADOW);
        }

        private static Transform Group(string groupName, Transform parentTrans)
        {
            Transform groupTrans = new GameObject(groupName).transform;
            groupTrans.SetParent(parentTrans, false);
            return groupTrans;
        }

        private static void Face(Transform bodyTrans, Vector2 direction)
        {
            if (direction.sqrMagnitude > 0.0001f)
            {
                bodyTrans.localRotation = Quaternion.LookRotation(World(direction));
            }
        }

        private static Vector3 World(Vector2 point, float height = 0f)
        {
            return new Vector3(point.x, height, point.y);
        }

        internal static Color ColorFor(uint rgb)
        {
            return new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        }
    }
}
