using System;
using System.Collections.Generic;
using UnityEngine;

namespace WreckingBall.Prototype
{
    internal enum BOT_KIND { SCOUT, SWARM, CHARGER, ELITE, BOSS, CRATE }
    internal enum RUN_STATE { PLAYING, EXTRACTED, WRECKED }

    internal sealed class PrototypeArenaSimulation
    {
        internal const float ARENA_X = 16f;
        internal const float ARENA_Z = 10f;
        internal const float EXTRACTION_AT = 120f;
        internal const float ELITE_AT = 240f;
        internal const float BOSS_AT = 420f;
        internal const float EXIT_HALF_WIDTH = 2.0f;
        internal const float EXIT_CROSSING_X = 17.05f;
        internal const float BOSS_PULSE_RADIUS = 3.4f;
        internal static readonly Vector2 EXIT_TERMINAL = new(13.6f, 0f);
        private const float EXIT_DELAY = 5f;
        private const float TERMINAL_RANGE = 2f;
        internal const float BALL_RADIUS = 0.65f;
        internal const float TETHER_LENGTH = 3.75f;
        internal const float OVERDRIVE_SPEED = 11.2f;
        private const float EARTHSHAKER_IMPACT_SPEED = 7.5f;
        private const float EARTHSHAKER_RADIUS = 2.85f;
        private const float VEHICLE_RADIUS = 0.58f;
        private const float MIN_HIT_SPEED = 3.3f;
        private const int BOT_LIMIT = 64;

        internal sealed class Bot
        {
            internal BOT_KIND Kind;
            internal Vector2 Position;
            internal Vector2 PreviousPosition;
            internal Vector2 Velocity;
            internal Vector2 Facing;
            internal Vector2 Knockback;
            internal Vector2 ChargeDirection;
            internal float Health;
            internal float MaxHealth;
            internal float DebrisTime;
            internal float ChargeCooldown;
            internal float ChargeWindup;
            internal float ChargeTime;
            internal float Recovery;
            internal float PulseWindup;
            internal bool ProducedDrones;
            internal bool DropsRepair;
            internal bool BallContact;
            internal ImpactChain Chain;
            internal ImpactChain MovingChain;
            internal int ChainDepth;
            internal bool Alive => Health > 0f;
            internal float Radius => Kind switch
            {
                BOT_KIND.SWARM => 0.35f,
                BOT_KIND.CHARGER => 0.63f,
                BOT_KIND.ELITE => 0.92f,
                BOT_KIND.BOSS => 1.53f,
                BOT_KIND.CRATE => 0.57f,
                _ => 0.49f
            };
            internal float Mass => Kind switch
            {
                BOT_KIND.SWARM => 0.67f,
                BOT_KIND.CHARGER => 1.32f,
                BOT_KIND.ELITE => 2.3f,
                BOT_KIND.BOSS => 5f,
                BOT_KIND.CRATE => 3f,
                _ => 1f
            };
        }

        internal sealed class ImpactChain
        {
            internal readonly HashSet<Bot> HIT_BOTS = new();
            internal float Time;
            internal int Kills;
            internal int Scrap;
            internal Vector2 LastKill;
        }

        internal sealed class ScrapPiece
        {
            internal Vector2 Position;
            internal int Value;
            internal bool Attracting;
            internal bool IsRepair;
        }

        internal event Action<Vector2, float, bool> Hit;
        internal event Action<Vector2, float> Shockwave;
        internal event Action<Vector2, BOT_KIND> Destroyed;
        internal event Action Collected;
        internal event Action PlayerHit;
        internal event Action BossKilled;

        private readonly List<Bot> BOTS = new();
        private readonly List<ScrapPiece> SCRAP = new();
        private readonly List<ImpactChain> CHAINS = new();
        private readonly List<(Bot Bot, float Fraction, Vector2 Normal)> BALL_HITS = new();
        private PrototypeRunUpgrades _upgrades;
        private System.Random _random;
        private float _spawnTimer;
        private float _boostDelay;
        private float _gateOpensAt;
        private int _spinDirection;
        private bool _eliteSpawned;
        private bool _spawnBossDrones;
        private Bot _boss;

        internal IReadOnlyList<Bot> Bots => BOTS;
        internal IReadOnlyList<ScrapPiece> Scrap => SCRAP;
        internal Vector2 VehiclePosition { get; private set; }
        internal Vector2 VehicleVelocity { get; private set; }
        internal Vector2 Facing { get; private set; }
        internal Vector2 BallPosition { get; private set; }
        internal Vector2 BallVelocity { get; private set; }
        internal Vector2 Anchor => Bound(VehiclePosition - Facing * 0.67f, BALL_RADIUS);
        internal float Time { get; private set; }
        internal float Health { get; private set; }
        internal float MaxHealth => 100f + _upgrades.Units(WORKSHOP_STAT.MAX_HEALTH);
        internal float Boost { get; private set; }
        internal bool Boosting { get; private set; }
        internal float Invulnerability { get; private set; }
        internal int Kills { get; private set; }
        internal int CollectedScrap { get; private set; }
        internal int BestChain { get; private set; }
        internal int RecentChain { get; private set; }
        internal float ChainNotice { get; private set; }
        internal float CycloneCharge { get; private set; }
        internal float MaxDirectHit { get; private set; }
        internal bool ElitePresent => _eliteSpawned && !EliteDefeated;
        internal bool EliteDefeated { get; private set; }
        internal bool BossDefeated { get; private set; }
        internal Bot ActiveBoss => _boss != null && _boss.Alive ? _boss : null;
        internal SHIP_SKILL Skill => _upgrades.SKILL;
        internal RUN_STATE State { get; private set; }
        internal bool ExitCalled => _gateOpensAt >= 0f;
        internal bool ExitOpen => ExitCalled && Time >= _gateOpensAt;
        internal float ExitCountdown => ExitCalled ? Mathf.Max(0f, _gateOpensAt - Time) : Mathf.Max(0f, EXTRACTION_AT - Time);
        internal bool NearTerminal => (VehiclePosition - EXIT_TERMINAL).sqrMagnitude <= TERMINAL_RANGE * TERMINAL_RANGE;
        private bool ReactionCore => Skill == SHIP_SKILL.REACTION_CORE;
        private float ChainSpeed => ReactionCore ? 2.9f : 3.6f;

        internal void Reset(PrototypeRunUpgrades upgrades)
        {
            BOTS.Clear();
            SCRAP.Clear();
            CHAINS.Clear();
            BALL_HITS.Clear();
            _upgrades = upgrades;
            _random = new System.Random(554);
            _spawnTimer = 3.7f;
            _boostDelay = 0f;
            _gateOpensAt = -1f;
            _spinDirection = 0;
            _eliteSpawned = false;
            _spawnBossDrones = false;
            _boss = null;
            Time = 0f;
            Health = MaxHealth;
            Boost = 1f;
            Boosting = false;
            Invulnerability = 0f;
            Kills = 0;
            CollectedScrap = 0;
            BestChain = 0;
            RecentChain = 0;
            ChainNotice = 0f;
            CycloneCharge = 0f;
            MaxDirectHit = 0f;
            EliteDefeated = false;
            BossDefeated = false;
            State = RUN_STATE.PLAYING;
            Facing = Vector2.up;
            VehiclePosition = new Vector2(0f, -2.3f);
            VehicleVelocity = Vector2.zero;
            BallPosition = Anchor - Facing * (TETHER_LENGTH - 0.1f);
            BallVelocity = Vector2.zero;

            SpawnBot(new Vector2(-3.2f, 4.2f), BOT_KIND.SCOUT);
            SpawnBot(new Vector2(3.8f, 4.9f), BOT_KIND.SCOUT);
            SpawnBot(new Vector2(7.1f, 2.1f), BOT_KIND.SWARM);
            SpawnBot(new Vector2(8.0f, 2.4f), BOT_KIND.SWARM);
            SpawnBot(new Vector2(8.3f, 1.5f), BOT_KIND.SWARM);
            SpawnBot(new Vector2(10.6f, -0.82f), BOT_KIND.CRATE).DropsRepair = true;
            SpawnBot(new Vector2(10.6f, 0.82f), BOT_KIND.CRATE);
            SpawnBot(new Vector2(-8.5f, 5.0f), BOT_KIND.CRATE).DropsRepair = true;
            SpawnBot(new Vector2(-5.1f, -6.1f), BOT_KIND.CRATE);
        }

        internal void CallExit()
        {
            if (!ExitCalled && NearTerminal && Time >= EXTRACTION_AT && State == RUN_STATE.PLAYING)
            {
                _gateOpensAt = Time + EXIT_DELAY;
            }
        }

        internal void Tick(Vector2 input, bool boost, bool brake, float step)
        {
            if (State != RUN_STATE.PLAYING)
            {
                return;
            }

            Time += step;
            Invulnerability = Mathf.Max(0f, Invulnerability - step);
            ChainNotice = Mathf.Max(0f, ChainNotice - step);
            Vector2 previousAnchor = Anchor;
            MoveVehicle(Vector2.ClampMagnitude(input, 1f), boost, brake, step);
            if (ExitOpen && VehiclePosition.x >= EXIT_CROSSING_X)
            {
                State = RUN_STATE.EXTRACTED;
                return;
            }

            Vector2 previousBall = BallPosition;
            MoveBall(previousAnchor, step);
            UpdateEncounters(step);
            MoveBots(step);
            SpawnBossDrones();
            HitWithBall(previousBall);
            TransferImpacts();
            CheckPlayerContact();
            BOTS.RemoveAll(bot => !bot.Alive && bot.DebrisTime <= 0f);
            if (Health <= 0f)
            {
                State = RUN_STATE.WRECKED;
                return;
            }

            UpdateLoot(step);
        }

        private void MoveVehicle(Vector2 input, bool boost, bool brake, float step)
        {
            bool moving = input.sqrMagnitude > 0.01f;
            Boosting = boost && moving && !brake && Boost > 0f && (Boosting || _boostDelay <= 0f);
            if (Boosting)
            {
                Boost = Mathf.Max(0f, Boost - step / 1.25f);
                _boostDelay = 0.65f;
            }
            else
            {
                _boostDelay = Mathf.Max(0f, _boostDelay - step);
                if (_boostDelay <= 0f)
                {
                    float recharge = 0.31f * (1f + 0.01f * _upgrades.Units(WORKSHOP_STAT.BOOST_RECHARGE));
                    Boost = Mathf.Min(1f, Boost + step * recharge);
                }
            }

            Vector2 targetVelocity = brake ? Vector2.zero : input * (Boosting ? 13.5f : 8.1f);
            float acceleration = brake ? 43f : Boosting ? 29f : moving ? 18f : 12f;
            float steering = 1f + 0.01f * _upgrades.Units(WORKSHOP_STAT.STEERING);
            if (moving && !brake)
            {
                if (!Boosting)
                {
                    acceleration *= 1f + 0.01f * _upgrades.Units(WORKSHOP_STAT.ACCELERATION);
                }
                if (VehicleVelocity.sqrMagnitude > 0.01f && Vector2.Dot(VehicleVelocity.normalized, input) < 0.84f)
                {
                    acceleration *= steering;
                }
            }
            VehicleVelocity = Vector2.MoveTowards(VehicleVelocity, targetVelocity, acceleration * step);
            if (moving)
            {
                float turn = Vector2.SignedAngle(Facing, input);
                float maxTurn = 305f * steering * step;
                float radians = Mathf.Clamp(turn, -maxTurn, maxTurn) * Mathf.Deg2Rad;
                Facing = new Vector2(Facing.x * Mathf.Cos(radians) - Facing.y * Mathf.Sin(radians), Facing.x * Mathf.Sin(radians) + Facing.y * Mathf.Cos(radians)).normalized;
            }

            Vector2 next = VehiclePosition + VehicleVelocity * step;
            VehiclePosition = Bound(next, VEHICLE_RADIUS + 0.12f);
            if (ExitOpen && next.x > ARENA_X - 0.7f && Mathf.Abs(next.y) <= EXIT_HALF_WIDTH - VEHICLE_RADIUS)
            {
                VehiclePosition = new Vector2(next.x, next.y);
            }
            VehicleVelocity = DampBlockedVelocity(VehicleVelocity, next, VehiclePosition, 0f);
            PushOutOfCrates();
        }

        private void PushOutOfCrates()
        {
            foreach (Bot obstacle in BOTS)
            {
                if (!obstacle.Alive || obstacle.Kind != BOT_KIND.CRATE)
                {
                    continue;
                }

                Vector2 offset = VehiclePosition - obstacle.Position;
                float radius = VEHICLE_RADIUS + obstacle.Radius;
                if (offset.sqrMagnitude >= radius * radius)
                {
                    continue;
                }

                Vector2 outward = offset.sqrMagnitude > 0.00001f ? offset.normalized : -Facing;
                VehiclePosition = Bound(obstacle.Position + outward * radius, VEHICLE_RADIUS + 0.12f);
                float inward = Vector2.Dot(VehicleVelocity, outward);
                if (inward < 0f)
                {
                    VehicleVelocity -= outward * inward;
                }
            }
        }

        private void MoveBall(Vector2 previousAnchor, float step)
        {
            Vector2 previousOffset = BallPosition - previousAnchor;
            BallVelocity *= Mathf.Exp(-0.30f * step);
            Vector2 next = BallPosition + BallVelocity * step;
            Vector2 anchor = Anchor;
            const float tetherLength = TETHER_LENGTH;
            Vector2 offset = next - anchor;
            if (offset.sqrMagnitude > tetherLength * tetherLength)
            {
                Vector2 outward = offset.normalized;
                next = anchor + outward * tetherLength;
                Vector2 anchorVelocity = (anchor - previousAnchor) / step;
                float extendingSpeed = Vector2.Dot(BallVelocity - anchorVelocity, outward);
                if (extendingSpeed > 0f)
                {
                    BallVelocity -= outward * extendingSpeed;
                }
            }

            BallPosition = Bound(next, BALL_RADIUS);
            BallVelocity = Vector2.ClampMagnitude(DampBlockedVelocity(BallVelocity, next, BallPosition, 0.43f), 18f);
            if (Skill == SHIP_SKILL.CYCLONE_CORE)
            {
                UpdateCyclone(previousOffset, BallPosition - anchor, tetherLength, step);
            }
        }

        private void UpdateCyclone(Vector2 previousOffset, Vector2 offset, float tetherLength, float step)
        {
            float minimumOrbitRadius = tetherLength * 0.5f;
            bool wideOrbit = previousOffset.sqrMagnitude >= minimumOrbitRadius * minimumOrbitRadius && offset.sqrMagnitude >= minimumOrbitRadius * minimumOrbitRadius;
            float turn = wideOrbit ? Vector2.SignedAngle(previousOffset, offset) : 0f;
            bool fastOrbit = Mathf.Abs(turn) >= 42f * step && BallVelocity.sqrMagnitude >= 6.5f * 6.5f;
            int direction = turn > 0f ? 1 : -1;
            if (fastOrbit && (_spinDirection == direction || CycloneCharge <= 0f))
            {
                _spinDirection = direction;
                CycloneCharge = Mathf.Clamp01(CycloneCharge + Mathf.Abs(turn) / 225f);
                return;
            }

            CycloneCharge = Mathf.MoveTowards(CycloneCharge, 0f, (fastOrbit ? 1.7f : 0.46f) * step);
        }

        private void UpdateEncounters(float step)
        {
            if (!_eliteSpawned && Time >= ELITE_AT)
            {
                _eliteSpawned = true;
                SpawnBot(EncounterPosition(), BOT_KIND.ELITE);
            }
            if (_boss == null && Time >= BOSS_AT)
            {
                _boss = SpawnBot(EncounterPosition(), BOT_KIND.BOSS);
            }
            if (_boss == null)
            {
                SpawnGroups(step);
            }
        }

        private Vector2 EncounterPosition()
        {
            return new Vector2(VehiclePosition.x > 0f ? -11.8f : 11.8f, VehiclePosition.y > 0f ? -5.8f : 5.8f);
        }

        private void SpawnBossDrones()
        {
            if (!_spawnBossDrones || ActiveBoss == null)
            {
                return;
            }

            _spawnBossDrones = false;
            Vector2 toward = (VehiclePosition - _boss.Position).normalized;
            if (toward == Vector2.zero)
            {
                toward = Vector2.up;
            }
            Vector2 side = new(-toward.y, toward.x);
            int reserve = Mathf.Min(3, BOT_LIMIT + 8 - BOTS.Count);
            for (int index = 0; index < reserve; index++)
            {
                Vector2 position = _boss.Position + toward * 2.1f + side * ((index - 1) * 1.12f);
                SpawnBot(Bound(position, 0.42f), BOT_KIND.SWARM);
            }
        }

        private void SpawnGroups(float step)
        {
            _spawnTimer -= step;
            if (_spawnTimer > 0f || BOTS.Count >= BOT_LIMIT)
            {
                return;
            }

            float pressure = Mathf.Clamp01(Time / BOSS_AT);
            _spawnTimer = Mathf.Lerp(4.1f, 1.5f, pressure);
            Vector2 edge = Vector2.zero;
            for (int attempt = 0; attempt < 7; attempt++)
            {
                float along = (float)_random.NextDouble() * 2f - 1f;
                edge = _random.Next(4) switch
                {
                    0 => new Vector2(-ARENA_X + 1.2f, along * (ARENA_Z - 1.5f)),
                    1 => new Vector2(ARENA_X - 1.2f, along * (ARENA_Z - 1.5f)),
                    2 => new Vector2(along * (ARENA_X - 1.5f), -ARENA_Z + 1.2f),
                    _ => new Vector2(along * (ARENA_X - 1.5f), ARENA_Z - 1.2f)
                };
                if ((edge - VehiclePosition).sqrMagnitude > 49f)
                {
                    break;
                }
            }
            if ((edge - VehiclePosition).sqrMagnitude <= 49f)
            {
                return;
            }

            double roll = _random.NextDouble();
            if (Time >= 28f && roll < 0.23d)
            {
                SpawnBot(edge, BOT_KIND.CHARGER);
                return;
            }

            bool swarm = roll < 0.72d;
            int members = swarm ? 3 + Mathf.FloorToInt(2f * pressure) : 1 + Mathf.FloorToInt(2f * pressure);
            for (int index = 0; index < members && BOTS.Count < BOT_LIMIT; index++)
            {
                Vector2 offset = new((index % 3 - 1) * 0.93f, (index / 3 - 0.5f) * 0.91f);
                SpawnBot(Bound(edge + offset, 0.89f), swarm ? BOT_KIND.SWARM : BOT_KIND.SCOUT);
            }
        }

        private Bot SpawnBot(Vector2 position, BOT_KIND kind)
        {
            float health = kind switch
            {
                BOT_KIND.SWARM => 15f,
                BOT_KIND.CHARGER => 46f,
                BOT_KIND.ELITE => 145f,
                BOT_KIND.BOSS => 440f,
                BOT_KIND.CRATE => 17f,
                _ => 28f
            };
            Bot bot = new()
            {
                Kind = kind,
                Position = position,
                PreviousPosition = position,
                Facing = (VehiclePosition - position).normalized,
                Health = health,
                MaxHealth = health,
                DropsRepair = kind == BOT_KIND.ELITE || (kind == BOT_KIND.SCOUT && _random.NextDouble() < 0.14d),
                ChargeCooldown = kind == BOT_KIND.BOSS ? 2.4f : 1.3f + (float)_random.NextDouble()
            };
            BOTS.Add(bot);
            return bot;
        }

        private void MoveBots(float step)
        {
            float chainSpeed = ChainSpeed;
            float knockbackDecay = ReactionCore ? 2.7f : 3.3f;
            float retainedKnockback = Mathf.Exp(-knockbackDecay * step);
            foreach (Bot bot in BOTS)
            {
                bot.PreviousPosition = bot.Position;
                bot.MovingChain = bot.Chain;
            }

            foreach (Bot bot in BOTS)
            {
                Vector2 motion;
                if (bot.Knockback.sqrMagnitude > 0.36f || !bot.Alive)
                {
                    motion = bot.Knockback;
                    bot.Knockback *= retainedKnockback;
                    if (!bot.Alive)
                    {
                        bot.DebrisTime -= step;
                    }
                }
                else if (bot.Kind == BOT_KIND.CRATE)
                {
                    motion = Vector2.zero;
                }
                else
                {
                    motion = Chase(bot, step);
                }

                Vector2 next = bot.Position + motion * step;
                bot.Position = Bound(next, bot.Radius);
                bot.Velocity = (bot.Position - bot.PreviousPosition) / step;
                if (next != bot.Position && bot.Knockback.sqrMagnitude >= chainSpeed * chainSpeed)
                {
                    if (bot.Alive)
                    {
                        Damage(bot, bot.Knockback.magnitude * 1.55f, bot.Chain);
                    }
                    Hit?.Invoke(bot.Position, 0.38f, false);
                    bot.Knockback = DampBlockedVelocity(bot.Knockback, next, bot.Position, 0.21f);
                }
            }
        }

        private Vector2 Chase(Bot bot, float step)
        {
            Vector2 toPlayer = VehiclePosition - bot.Position;
            if (bot.Kind == BOT_KIND.BOSS)
            {
                return MoveBoss(bot, toPlayer, step);
            }
            if (bot.Kind == BOT_KIND.CHARGER || bot.Kind == BOT_KIND.ELITE)
            {
                if (bot.ChargeWindup > 0f)
                {
                    bot.ChargeWindup -= step;
                    if (bot.ChargeWindup <= 0f)
                    {
                        bot.ChargeTime = bot.Kind == BOT_KIND.ELITE ? 0.68f : 0.57f;
                    }
                    return Vector2.zero;
                }
                if (bot.ChargeTime > 0f)
                {
                    bot.ChargeTime -= step;
                    return bot.ChargeDirection * (bot.Kind == BOT_KIND.ELITE ? 14.1f : 13.4f);
                }

                bot.ChargeCooldown -= step;
                if (bot.ChargeCooldown <= 0f && toPlayer.sqrMagnitude < 81f && toPlayer.sqrMagnitude > 5.5f)
                {
                    bot.ChargeCooldown = 3.6f;
                    bot.ChargeWindup = bot.Kind == BOT_KIND.ELITE ? 0.79f : 0.65f;
                    bot.ChargeDirection = (toPlayer + VehicleVelocity * 0.30f).normalized;
                    bot.Facing = bot.ChargeDirection;
                    return Vector2.zero;
                }
            }

            Vector2 separation = Vector2.zero;
            foreach (Bot other in BOTS)
            {
                if (other == bot || !other.Alive)
                {
                    continue;
                }
                Vector2 away = bot.PreviousPosition - other.PreviousPosition;
                float range = (bot.Radius + other.Radius) * 0.96f;
                float distance = away.magnitude;
                if (distance < range && distance > 0.001f)
                {
                    separation += away / distance * ((range - distance) / range);
                }
            }

            float speed = bot.Kind switch
            {
                BOT_KIND.SWARM => 4.0f,
                BOT_KIND.CHARGER => 3.15f,
                BOT_KIND.ELITE => 3.05f,
                _ => 2.85f
            };
            Vector2 direction = Vector2.ClampMagnitude(toPlayer.normalized + separation * 0.91f, 1f);
            if (direction.sqrMagnitude > 0.02f)
            {
                bot.Facing = direction.normalized;
            }
            return direction * speed;
        }

        private Vector2 MoveBoss(Bot boss, Vector2 toPlayer, float step)
        {
            if (boss.ChargeWindup > 0f)
            {
                boss.ChargeWindup -= step;
                if (boss.ChargeWindup <= 0f)
                {
                    boss.ChargeTime = 0.73f;
                }
                return Vector2.zero;
            }
            if (boss.ChargeTime > 0f)
            {
                boss.ChargeTime -= step;
                if (boss.ChargeTime <= 0f)
                {
                    boss.Recovery = 1.75f;
                }
                return boss.ChargeDirection * 13.8f;
            }
            if (boss.Recovery > 0f)
            {
                boss.Recovery -= step;
                if (boss.Recovery <= 0f)
                {
                    boss.PulseWindup = 0.8f;
                }
                return Vector2.zero;
            }
            if (boss.PulseWindup > 0f)
            {
                boss.PulseWindup -= step;
                if (boss.PulseWindup <= 0f)
                {
                    if (toPlayer.sqrMagnitude <= BOSS_PULSE_RADIUS * BOSS_PULSE_RADIUS)
                    {
                        HurtPlayer(16f);
                    }
                    Hit?.Invoke(boss.Position, 0.9f, false);
                    boss.ChargeCooldown = 1.8f;
                    boss.ProducedDrones = false;
                }
                return Vector2.zero;
            }

            boss.ChargeCooldown -= step;
            if (boss.ChargeCooldown <= 0f)
            {
                if (!boss.ProducedDrones)
                {
                    boss.ProducedDrones = true;
                    boss.ChargeCooldown = 0.64f;
                    _spawnBossDrones = true;
                }
                else
                {
                    boss.ChargeWindup = 0.95f;
                    boss.ChargeDirection = (toPlayer + VehicleVelocity * 0.36f).normalized;
                    if (boss.ChargeDirection == Vector2.zero)
                    {
                        boss.ChargeDirection = boss.Facing;
                    }
                    boss.Facing = boss.ChargeDirection;
                }
                return Vector2.zero;
            }

            if (toPlayer.sqrMagnitude > 0.01f)
            {
                boss.Facing = toPlayer.normalized;
            }
            return toPlayer.sqrMagnitude > 9f ? boss.Facing * 2.35f : Vector2.zero;
        }

        private void HitWithBall(Vector2 previousBall)
        {
            BALL_HITS.Clear();
            foreach (Bot bot in BOTS)
            {
                float radius = BALL_RADIUS + bot.Radius;
                if ((previousBall - bot.PreviousPosition).sqrMagnitude > (radius + 0.09f) * (radius + 0.09f))
                {
                    bot.BallContact = false;
                }
                if (BallVelocity.sqrMagnitude >= MIN_HIT_SPEED * MIN_HIT_SPEED && bot.Alive && !bot.BallContact && Sweep(previousBall, BallPosition, bot.PreviousPosition, bot.Position, radius, out float fraction, out Vector2 normal))
                {
                    BALL_HITS.Add((bot, fraction, normal));
                }
            }

            BALL_HITS.Sort((left, right) => left.Fraction.CompareTo(right.Fraction));
            float damageMultiplier = (1f + 0.01f * _upgrades.Units(WORKSHOP_STAT.DIRECT_DAMAGE)) * (1f + 0.5f * CycloneCharge);
            float knockbackMultiplier = (1f + 0.01f * _upgrades.Units(WORKSHOP_STAT.KNOCKBACK)) * (1f + 0.3f * CycloneCharge);
            float momentumLoss = (1f - 0.01f * _upgrades.Units(WORKSHOP_STAT.IMPACT_RETENTION)) * (1f - 0.35f * CycloneCharge);
            foreach (var hit in BALL_HITS)
            {
                Bot bot = hit.Bot;
                Vector2 normal = hit.Normal;
                float approachSpeed = Vector2.Dot(BallVelocity - bot.Velocity, normal);
                if (!bot.Alive || Vector2.Dot(BallVelocity, normal) < 0.8f || approachSpeed < MIN_HIT_SPEED)
                {
                    continue;
                }

                bot.BallContact = true;
                bool overdrive = BallVelocity.sqrMagnitude >= OVERDRIVE_SPEED * OVERDRIVE_SPEED && approachSpeed >= EARTHSHAKER_IMPACT_SPEED;
                ImpactChain chain = new() { Time = ReactionCore ? 2.15f : 1.6f };
                chain.HIT_BOTS.Add(bot);
                CHAINS.Add(chain);
                float damage = 36f * Mathf.Pow(Mathf.Min(approachSpeed / 9f, 1.83f), 1.5f) * damageMultiplier;
                if (bot.Kind != BOT_KIND.CRATE)
                {
                    MaxDirectHit = Mathf.Max(MaxDirectHit, damage);
                }
                Vector2 direction = (normal * 0.68f + BallVelocity.normalized * 0.32f).normalized;
                float impulse = (2.6f + approachSpeed * 1.48f) * knockbackMultiplier / bot.Mass;
                ApplyImpulse(bot, chain, direction, impulse, 0, 22f * Mathf.Sqrt(knockbackMultiplier));
                Damage(bot, damage, chain);
                Hit?.Invoke(bot.Position, Mathf.Clamp01(approachSpeed / 13f), overdrive);
                if (Skill == SHIP_SKILL.EARTHSHAKER && overdrive && bot.Kind != BOT_KIND.CRATE)
                {
                    ApplyShockwave(bot, chain, direction, approachSpeed);
                }
                float baseLoss = bot.Kind switch
                {
                    BOT_KIND.CHARGER => 0.33f,
                    BOT_KIND.SWARM => 0.06f,
                    BOT_KIND.ELITE => 0.38f,
                    BOT_KIND.BOSS => 0.43f,
                    _ => 0.12f
                };
                BallVelocity *= 1f - baseLoss * momentumLoss;
            }
        }

        private void ApplyShockwave(Bot struck, ImpactChain chain, Vector2 fallbackDirection, float approachSpeed)
        {
            Shockwave?.Invoke(struck.Position, EARTHSHAKER_RADIUS);
            foreach (Bot target in BOTS)
            {
                Vector2 offset = target.Position - struck.Position;
                if (!target.Alive || target.Kind == BOT_KIND.CRATE || offset.sqrMagnitude >= EARTHSHAKER_RADIUS * EARTHSHAKER_RADIUS || !chain.HIT_BOTS.Add(target))
                {
                    continue;
                }

                float distance = offset.magnitude;
                float strength = 1f - distance / EARTHSHAKER_RADIUS;
                Vector2 direction = distance > 0.001f ? offset / distance : fallbackDirection;
                ApplyImpulse(target, chain, direction, (4f + 9f * strength) / target.Mass, 1);
                Damage(target, (0.75f + 1.15f * strength) * approachSpeed, null);
            }
        }

        private void TransferImpacts()
        {
            bool reactionCore = ReactionCore;
            float minMomentum = ChainSpeed;
            int maxDepth = reactionCore ? 9 : 7;
            float transfer = reactionCore ? 0.88f : 0.72f;
            float retention = reactionCore ? 0.92f : 0.82f;
            foreach (Bot source in BOTS)
            {
                ImpactChain chain = source.Chain;
                float momentum = source.Knockback.magnitude;
                if (chain == null || chain != source.MovingChain || chain.Time <= 0f || momentum < minMomentum || source.ChainDepth >= maxDepth || source.PreviousPosition == source.Position)
                {
                    continue;
                }

                foreach (Bot target in BOTS)
                {
                    if (target == source || !target.Alive || chain.HIT_BOTS.Contains(target))
                    {
                        continue;
                    }
                    if (!Sweep(source.PreviousPosition, source.Position, target.PreviousPosition, target.Position, source.Radius + target.Radius, out _, out Vector2 normal))
                    {
                        continue;
                    }
                    if (Vector2.Dot(source.Knockback, normal) < minMomentum)
                    {
                        continue;
                    }

                    chain.HIT_BOTS.Add(target);
                    Vector2 direction = (source.Knockback.normalized * 0.58f + normal * 0.42f).normalized;
                    ApplyImpulse(target, chain, direction, momentum * transfer / Mathf.Max(0.85f, target.Mass), source.ChainDepth + 1);
                    Damage(target, momentum * 1.7f, chain);
                    Hit?.Invoke(target.Position, Mathf.Clamp01(momentum / 22f), false);
                    source.Knockback *= retention;
                    momentum *= retention;
                    if (momentum < minMomentum)
                    {
                        break;
                    }
                }
            }
        }

        private static void ApplyImpulse(Bot bot, ImpactChain chain, Vector2 direction, float speed, int depth, float speedCap = 22f)
        {
            if (bot.Kind == BOT_KIND.BOSS || bot.Kind == BOT_KIND.CRATE)
            {
                return;
            }

            bot.Chain = chain;
            bot.ChainDepth = depth;
            bot.Knockback = direction * Mathf.Min(speedCap, speed);
            bot.ChargeWindup = 0f;
            bot.ChargeTime = 0f;
        }

        private void Damage(Bot bot, float damage, ImpactChain chain)
        {
            bot.Health -= damage;
            if (bot.Alive)
            {
                return;
            }

            bot.DebrisTime = ReactionCore ? 0.72f : 0.55f;
            int scrapValue = bot.Kind switch
            {
                BOT_KIND.SWARM => 1,
                BOT_KIND.CHARGER => 5,
                BOT_KIND.ELITE => 25,
                BOT_KIND.BOSS => 40,
                BOT_KIND.CRATE => 4,
                _ => 2
            };
            SCRAP.Add(new ScrapPiece { Position = bot.Position, Value = scrapValue });
            if (bot.DropsRepair)
            {
                SCRAP.Add(new ScrapPiece { Position = Bound(bot.Position + Vector2.right * 0.65f, 0.36f), IsRepair = true });
            }
            Destroyed?.Invoke(bot.Position, bot.Kind);
            if (bot.Kind == BOT_KIND.CRATE)
            {
                return;
            }

            Kills++;
            if (chain != null && chain.Time > 0f)
            {
                chain.Kills++;
                chain.Scrap += scrapValue;
                chain.LastKill = bot.Position;
                BestChain = Mathf.Max(BestChain, chain.Kills);
                if (chain.Kills >= 2)
                {
                    RecentChain = chain.Kills;
                    ChainNotice = 1.45f;
                }
            }
            if (bot.Kind == BOT_KIND.ELITE)
            {
                EliteDefeated = true;
            }
            else if (bot.Kind == BOT_KIND.BOSS)
            {
                BossDefeated = true;
                BossKilled?.Invoke();
            }
        }

        private void CheckPlayerContact()
        {
            if (Invulnerability > 0f)
            {
                return;
            }
            float chainSpeed = ChainSpeed;
            foreach (Bot bot in BOTS)
            {
                float radius = VEHICLE_RADIUS + bot.Radius;
                if (!bot.Alive || bot.Kind == BOT_KIND.CRATE || bot.Knockback.sqrMagnitude >= chainSpeed * chainSpeed || (VehiclePosition - bot.Position).sqrMagnitude > radius * radius)
                {
                    continue;
                }
                bool charging = bot.ChargeTime > 0f;
                float damage = bot.Kind switch
                {
                    BOT_KIND.SWARM => 3f,
                    BOT_KIND.CHARGER => charging ? 10f : 5f,
                    BOT_KIND.ELITE => charging ? 16f : 8f,
                    BOT_KIND.BOSS => charging ? 24f : 12f,
                    _ => 5f
                };
                HurtPlayer(damage);
                return;
            }
        }

        private void HurtPlayer(float damage)
        {
            if (Invulnerability > 0f || Health <= 0f)
            {
                return;
            }

            damage *= 1f - 0.005f * _upgrades.Units(WORKSHOP_STAT.DAMAGE_REDUCTION);
            Health = Mathf.Max(0f, Health - damage);
            Invulnerability = 1.25f;
            PlayerHit?.Invoke();
        }

        private void UpdateLoot(float step)
        {
            for (int index = CHAINS.Count - 1; index >= 0; index--)
            {
                ImpactChain chain = CHAINS[index];
                chain.Time -= step;
                if (chain.Time > 0f)
                {
                    continue;
                }
                if (chain.Kills >= 5)
                {
                    float rate = chain.Kills >= 20 ? 0.3f : chain.Kills >= 10 ? 0.2f : 0.1f;
                    rate += 0.005f * _upgrades.Units(WORKSHOP_STAT.CHAIN_BONUS);
                    SCRAP.Add(new ScrapPiece { Position = chain.LastKill, Value = Mathf.CeilToInt(chain.Scrap * rate) });
                }
                CHAINS.RemoveAt(index);
            }

            bool collected = false;
            float pickupRadius = 1.62f * (1f + 0.02f * _upgrades.Units(WORKSHOP_STAT.PICKUP_RADIUS));
            float pickupSpeed = 16.5f * (1f + 0.01f * _upgrades.Units(WORKSHOP_STAT.PICKUP_SPEED));
            for (int index = SCRAP.Count - 1; index >= 0; index--)
            {
                ScrapPiece scrap = SCRAP[index];
                if (scrap.IsRepair && Health >= MaxHealth)
                {
                    continue;
                }
                float distance = (VehiclePosition - scrap.Position).sqrMagnitude;
                if (distance < pickupRadius * pickupRadius)
                {
                    scrap.Attracting = true;
                }
                if (!scrap.Attracting)
                {
                    continue;
                }
                float attractionSpeed = scrap.IsRepair ? 16.5f : pickupSpeed;
                scrap.Position = Vector2.MoveTowards(scrap.Position, VehiclePosition, attractionSpeed * step);
                if (distance <= 0.47f * 0.47f)
                {
                    if (scrap.IsRepair)
                    {
                        Health = Mathf.Min(MaxHealth, Health + 25f + 0.5f * _upgrades.Units(WORKSHOP_STAT.REPAIR_STRENGTH));
                    }
                    else
                    {
                        CollectedScrap += scrap.Value;
                    }
                    SCRAP.RemoveAt(index);
                    collected = true;
                }
            }
            if (collected)
            {
                Collected?.Invoke();
            }
        }

        private static Vector2 Bound(Vector2 position, float radius)
        {
            return new Vector2(Mathf.Clamp(position.x, -ARENA_X + radius, ARENA_X - radius), Mathf.Clamp(position.y, -ARENA_Z + radius, ARENA_Z - radius));
        }

        private static Vector2 DampBlockedVelocity(Vector2 velocity, Vector2 next, Vector2 bounded, float bounce)
        {
            if (!Mathf.Approximately(next.x, bounded.x))
            {
                velocity.x = -velocity.x * bounce;
            }
            if (!Mathf.Approximately(next.y, bounded.y))
            {
                velocity.y = -velocity.y * bounce;
            }
            return velocity;
        }

        private static bool Sweep(Vector2 start, Vector2 end, Vector2 targetStart, Vector2 targetEnd, float radius, out float fraction, out Vector2 normal)
        {
            Vector2 offset = targetStart - start;
            Vector2 delta = end - start - (targetEnd - targetStart);
            float constant = offset.sqrMagnitude - radius * radius;
            fraction = 0f;
            normal = offset.normalized;
            if (constant <= 0f)
            {
                if (normal.sqrMagnitude < 0.001f)
                {
                    normal = delta.normalized;
                }
                return true;
            }

            float length = delta.sqrMagnitude;
            float projected = Vector2.Dot(delta, offset);
            float discriminant = projected * projected - length * constant;
            if (length < 0.000001f || projected <= 0f || discriminant < 0f)
            {
                return false;
            }

            fraction = (projected - Mathf.Sqrt(discriminant)) / length;
            if (fraction < 0f || fraction > 1f)
            {
                return false;
            }
            normal = (offset - delta * fraction).normalized;
            return true;
        }
    }
}
