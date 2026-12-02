using System;
using UnityEngine;

namespace WreckingBall.Prototype
{
    internal enum WORKSHOP_STAT
    {
        ACCELERATION, STEERING, BOOST_RECHARGE,
        DIRECT_DAMAGE, IMPACT_RETENTION, KNOCKBACK,
        PICKUP_RADIUS, PICKUP_SPEED, CHAIN_BONUS,
        MAX_HEALTH, DAMAGE_REDUCTION, REPAIR_STRENGTH
    }

    internal enum SHIP_SKILL { NONE, EARTHSHAKER, REACTION_CORE, CYCLONE_CORE }
    internal enum PURCHASE_MODE { ONE, MILESTONE, MAXIMUM }

    internal readonly struct PurchaseQuote
    {
        internal readonly int LEVELS;
        internal readonly int COST;

        internal PurchaseQuote(int levels, int cost)
        {
            LEVELS = levels;
            COST = cost;
        }
    }

    internal readonly struct PrototypeRunUpgrades
    {
        private readonly int[] RANKS;
        internal readonly SHIP_SKILL SKILL;

        internal PrototypeRunUpgrades(int[] ranks, SHIP_SKILL skill)
        {
            RANKS = (int[])ranks.Clone();
            SKILL = skill;
        }

        internal float Units(WORKSHOP_STAT stat)
        {
            return RANKS == null ? 0 : PrototypeWorkshop.EffectUnits(RANKS[(int)stat]);
        }
    }

    internal sealed class PrototypeWorkshop
    {
        internal const int RANK_LIMIT = 5;
        internal const int STAT_COUNT = 12;
        private const string SAVE_KEY = "WreckingBall.FoundryPrototype.v1";
        private static readonly int[] PRIMARY_COSTS = { 5, 7, 9, 12, 16 };
        private static readonly int[] SECONDARY_COSTS = { 4, 5, 7, 9, 12 };

        [Serializable]
        private sealed class SaveData
        {
            public int Bank;
            public int Modules;
            public int[] Ranks = new int[STAT_COUNT];
            public int[] Spent = new int[STAT_COUNT];
            public int OpenSkills;
            public SHIP_SKILL Equipped;
            public bool BossDefeated;
            public int SortieId;
            public int LastSettled;
        }

        private readonly SaveData DATA;

        internal int Bank => DATA.Bank;
        internal int Modules => DATA.Modules;
        internal SHIP_SKILL Equipped => DATA.Equipped;
        internal bool BossDefeated => DATA.BossDefeated;

        internal PrototypeWorkshop()
        {
            string json = PlayerPrefs.GetString(SAVE_KEY);
            SaveData loaded = null;
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    loaded = JsonUtility.FromJson<SaveData>(json);
                }
                catch (ArgumentException exception)
                {
                    Debug.LogWarning("폐공장 프로토타입의 저장 데이터를 읽지 못했습니다. " + exception.Message);
                }
            }

            DATA = loaded != null && loaded.Ranks?.Length == STAT_COUNT && loaded.Spent?.Length == STAT_COUNT ? loaded : new SaveData();
        }

        internal int Rank(WORKSHOP_STAT stat)
        {
            return DATA.Ranks[(int)stat];
        }

        internal int Invested(WORKSHOP_STAT stat)
        {
            return DATA.Spent[(int)stat];
        }

        internal static int EffectUnits(int rank)
        {
            return rank + 4 * (rank / 5);
        }

        internal PurchaseQuote Quote(WORKSHOP_STAT stat, PURCHASE_MODE mode)
        {
            int rank = Rank(stat);
            int target = mode == PURCHASE_MODE.ONE ? Mathf.Min(rank + 1, RANK_LIMIT) : RANK_LIMIT;
            int[] prices = (int)stat % 3 == 0 ? PRIMARY_COSTS : SECONDARY_COSTS;
            int cost = 0;
            int levels = 0;
            for (int index = rank; index < target; index++)
            {
                int nextCost = cost + prices[index];
                if (mode == PURCHASE_MODE.MAXIMUM && nextCost > Bank)
                {
                    break;
                }
                cost = nextCost;
                levels++;
            }
            return new PurchaseQuote(levels, cost);
        }

        internal void Buy(WORKSHOP_STAT stat, PURCHASE_MODE mode)
        {
            PurchaseQuote quote = Quote(stat, mode);
            if (quote.LEVELS == 0 || quote.COST > Bank)
            {
                return;
            }

            int index = (int)stat;
            DATA.Ranks[index] += quote.LEVELS;
            DATA.Spent[index] += quote.COST;
            DATA.Bank -= quote.COST;
            Save();
        }

        internal void Refund(WORKSHOP_STAT stat)
        {
            int index = (int)stat;
            if (DATA.Ranks[index] == 0)
            {
                return;
            }

            DATA.Bank += DATA.Spent[index];
            DATA.Ranks[index] = 0;
            DATA.Spent[index] = 0;
            Save();
        }

        internal bool KnowsSkill(SHIP_SKILL skill)
        {
            return skill != SHIP_SKILL.NONE && (DATA.OpenSkills & (1 << (int)skill)) != 0;
        }

        internal void Unlock(SHIP_SKILL skill)
        {
            if (skill == SHIP_SKILL.NONE || KnowsSkill(skill) || DATA.Modules == 0)
            {
                return;
            }

            DATA.Modules--;
            DATA.OpenSkills |= 1 << (int)skill;
            Save();
        }

        internal void Equip(SHIP_SKILL skill)
        {
            if (skill != SHIP_SKILL.NONE && !KnowsSkill(skill))
            {
                return;
            }

            DATA.Equipped = skill;
            Save();
        }

        internal bool AwardFirstBoss()
        {
            if (DATA.BossDefeated)
            {
                return false;
            }

            DATA.BossDefeated = true;
            DATA.Modules++;
            Save();
            return true;
        }

        internal int BeginSortie(out PrototypeRunUpgrades upgrades)
        {
            upgrades = new PrototypeRunUpgrades(DATA.Ranks, DATA.Equipped);
            DATA.SortieId++;
            Save();
            return DATA.SortieId;
        }

        internal static int Payout(int recovered, bool extracted)
        {
            return extracted ? recovered : recovered / 5;
        }

        internal int Settle(int sortieId, int recovered, bool extracted)
        {
            if (sortieId <= DATA.LastSettled || sortieId != DATA.SortieId)
            {
                return 0;
            }

            int payout = Payout(recovered, extracted);
            DATA.Bank += payout;
            DATA.LastSettled = sortieId;
            Save();
            return payout;
        }

        private void Save()
        {
            PlayerPrefs.SetString(SAVE_KEY, JsonUtility.ToJson(DATA));
            PlayerPrefs.Save();
        }
    }
}
