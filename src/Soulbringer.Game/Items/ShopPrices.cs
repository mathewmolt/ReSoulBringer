// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Items
{
    // The merchants' prices (docs/mechanics/shops.md 4). V is the template value (+0x4c); results truncate to int and
    // are at least 1 unless the multiplier is 0. Float arithmetic as the original's x87 code (single constants).
    public static class ShopPrices
    {
        // was: shop_calc_buy_cost (0x63d374)
        public static int Buy(Item it, float buyMult)
        {
            if (buyMult == 0.0f)
                return 0;
            double r = (double)it.Def.Value * buyMult;
            if (r < 1.0)
                r = 1.0;
            return (int)r;
        }

        // Fully repaired (or durability-less) items pay V * mult, damaged ones half of that (cond / max is integer
        // division). was: shop_calc_sell_price (0x63cfe4)
        public static int Sell(Item it, float sellMult)
        {
            int value = it.Def.Value;
            int maxdur = it.Def.MaxCondition;
            double v;
            if (maxdur == 0)
                v = (double)value * sellMult;
            else
            {
                int q = it.Condition / maxdur;
                int half = value >> 1;
                v = sellMult * ((q + 1.0) * half);
            }
            if (sellMult == 0.0f)
                return 0;
            if (v < 1.0)
                v = 1.0;
            return (int)v;
        }

        // V * 0.5 * buyMult * (max - cond) / max. was: shop_calc_repair_cost (0x63d584)
        public static int Repair(Item it, float buyMult)
        {
            int max = it.Def.MaxCondition;
            if (max <= 0)
                return 1;
            double r = it.Def.Value * 0.5 * buyMult * (max - it.Condition) / max;
            return r < 1.0 ? 1 : (int)r;
        }

        // V * 0.01 * missing charges. was: shop_calc_recharge_cost (0x63d754)
        public static int Recharge(Item it)
        {
            double r = it.Def.Value * 0.01 * (it.Def.MaxCharges - it.Charges);
            return r < 1.0 ? 1 : (int)r;
        }

        // V * 0.05. was: shop_calc_identify_cost (0x63d914)
        public static int Identify(Item it)
        {
            double r = it.Def.Value * 0.05;
            return r < 1.0 ? 1 : (int)r;
        }
    }
}
