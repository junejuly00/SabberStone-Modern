// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using M63 = SabberStoneCore.CardSets.Standard.GoldwingMinionsCardsGen;
using M64 = SabberStoneCore.CardSets.Standard.EmeraldDreamMechanics;
using M74 = SabberStoneCore.CardSets.Standard.StrangeEnergyMinionsCardsGen;

namespace SabberStoneCore.CardSets.Standard
{
    internal static class BattleOfTheBandsCardsGen
    {
        private static CardDef Effect(Action<Game, Controller, IEntity, IPlayable, TaskStack> action) =>
            new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, st) => action(g, c, s, t, st)) });

        private static IEnumerable<IPlayable> DifferentTypes(Game game, IEnumerable<IPlayable> cards)
        {
            var candidates = cards.Where(p => p.Card.Type == CardType.MINION).ToList();
            var races = Enum.GetValues(typeof(Race)).Cast<Race>()
                .Where(r => r != Race.INVALID && r != Race.ALL && r != Race.BLANK).ToArray();
            var used = new HashSet<Race>();
            while (true)
            {
                IPlayable chosen = M74.RandomOf(game, candidates.Where(p => races.Any(r =>
                    !used.Contains(r) && p.Card.IsRace(r))).ToList());
                if (chosen == null) yield break;
                used.Add(races.First(r => !used.Contains(r) && chosen.Card.IsRace(r)));
                candidates.Remove(chosen);
                yield return chosen;
            }
        }

        internal static void OnReturnedToHand(Minion minion)
        {
            if (minion.Card.Id != "EDR_781" || minion.Zone != minion.Controller.HandZone) return;
            for (int i = 0; i < 2 && !minion.Controller.BoardZone.IsFull; i++)
                M63.Summon(minion.Game, minion.Controller, minion,
                    M63.RandomCard(minion.Game, card => card.Type == CardType.MINION && card.Cost == 2));
        }

        internal static void OnCorpsesSpent(Controller controller, int amount)
        {
            foreach (IPlayable spell in controller.HandZone.Concat(controller.DeckZone)
                .Where(p => p.Card.Id == "ETC_210").ToArray())
                for (int i = 0; i < amount; i++)
                {
                    GameTag[] eligible = spell[GameTag.TAG_SCRIPT_DATA_NUM_2] < 7
                        ? new[] { GameTag.TAG_SCRIPT_DATA_NUM_1, GameTag.TAG_SCRIPT_DATA_NUM_2, (GameTag)2889, (GameTag)2919 }
                        : new[] { GameTag.TAG_SCRIPT_DATA_NUM_1, (GameTag)2889, (GameTag)2919 };
                    controller.Game.OnRandomHappened(true);
                    spell[eligible[controller.Game.Random.Next(eligible.Length)]]++;
                }
        }

        internal static void AddAll(IDictionary<string, CardDef> cards)
        {
            M64.UntargetedLocations.Add("EDR_520");
            cards["EDR_014"] = Effect((g, c, s, t, st) =>
            {
                if (!(s is Minion saber) || ((Playable)saber).PlayedCost > 3) return;
                for (int i = 0; i < 2 && saber.Zone == c.BoardZone && !saber.ToBeDestroyed; i++)
                {
                    Minion enemy = M74.RandomOf(g, M74.Row(c.Opponent).Where(m => !m.ToBeDestroyed).ToList());
                    if (enemy == null) break;
                    new AttackTask(EntityType.SOURCE, EntityType.TARGET).Process(g, c, s, enemy, st);
                    g.DeathProcessingAndAuraUpdate();
                }
            });
            cards["EDR_230"] = Effect((g, c, s, t, st) =>
            {
                foreach (IPlayable minion in c.DeckZone.Reverse().Where(p => p.Card.Type == CardType.MINION).Take(3).ToArray())
                    M74.Enchant(g, s, minion, "EDR_230e");
            });
            cards["EDR_230e"] = new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(4)) });
            cards["EDR_238"] = Effect((g, c, s, t, st) =>
            {
                Card[] dead = c.GraveyardZone.OfType<Minion>().Where(m => m.ToBeDestroyed && m.Card.Cost >= 8)
                    .Select(m => m.Card).GroupBy(card => card.Id).Select(group => group.First()).ToArray();
                foreach (Card card in dead.OrderBy(_ => g.Random.Next()).ToArray())
                    M63.Summon(g, c, s, card);
            });
            cards["EDR_520"] = Effect((g, c, s, t, st) =>
            {
                int mana = c.UseAllMana();
                c.TotalManaSpentThisGame += mana;
                Generic.NotifyManaSpent(c, (IPlayable)s, mana);
                new CastRandomSpellTask(card => card.Cost == mana && !card.IsQuest && Cards.CanGenerate(card)).Process(g, c, s, null, st);
            });
            cards["EDR_526"] = Effect((g, c, s, t, st) =>
            {
                int count = c.PlayHistory.Count(h => h.SourceCard.Id == "EDR_526");
                var available = c.Opponent.HandZone.ToList();
                for (int i = 0; i < Math.Max(1, count) && available.Count > 0; i++)
                {
                    IPlayable chosen = M74.RandomOf(g, available);
                    available.Remove(chosen);
                    M74.Enchant(g, s, chosen, "EDR_526e", g.Turn + 1);
                }
            });
            cards["EDR_526e"] = new CardDef(new Power
            {
                Enchant = new Enchant(M64.DistractedUntilTurn, EffectOperator.SET)
            });
            cards["EDR_781"] = new CardDef();

            cards["END_006"] = Effect((g, c, s, t, st) =>
            {
                M74.Enchant(g, s, c.Hero, "BAR_891e2");
                M74.Enchant(g, s, c, "END_006e", 2);
            });
            cards["END_006e"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        var schedule = (Enchantment)s;
                        M74.Enchant(g, schedule, c.Hero, "BAR_891e2");
                        if (--schedule[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0) schedule.Remove();
                    })
                }
            });
            cards["ETC_089"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.ALL,
                    EitherTurn = true,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        g.OnRandomHappened(true);
                        M74.Enchant(g, s, s, g.Random.Next(2) == 0 ? "ETC_089e" : "ETC_089e2");
                    })
                }
            });
            cards["ETC_089e"] = new CardDef(new Power { Enchant = new Enchant(Effects.Attack_N(-1)) });
            cards["ETC_089e2"] = new CardDef(new Power { Enchant = new Enchant(Effects.Health_N(-1)) });
            var surf = new CustomTask((g, c, s, t, st) =>
            {
                IEntity original = s is Enchantment enchantment ? enchantment.Target : s;
                Minion chosen = M74.RandomOf(g, M74.Row(c).Concat(M74.Row(c.Opponent))
                    .Where(m => m.Id != original.Id && !m.ToBeDestroyed).ToList());
                M74.Enchant(g, s, chosen, "ETC_104e");
            });
            cards["ETC_104"] = new CardDef(new Power { DeathrattleTask = surf });
            cards["ETC_104e"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(1)), DeathrattleTask = surf
            });
            cards["ETC_121"] = Effect((g, c, s, t, st) =>
            {
                foreach (IPlayable minion in DifferentTypes(g, c.HandZone).ToArray())
                    Generic.Copy(c, s, minion, Zone.HAND);
            });
            string[] barrels = { "ETC_207", "ETC_207t", "ETC_207t2" };
            for (int i = 0; i < barrels.Length; i++)
            {
                string next = i + 1 < barrels.Length ? barrels[i + 1] : null;
                cards[barrels[i]] = Effect((g, c, s, t, st) =>
                {
                    M63.Summon(g, c, s, Cards.FromId("CS2_127"));
                    if (next != null) M64.AddCopy(c, s, Cards.FromId(next));
                });
            }
            cards["ETC_210"] = new CardDef(new Dictionary<PlayReq, int>
            {
                { PlayReq.REQ_TARGET_TO_PLAY, 0 }
            }, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    new DamageTask(s[GameTag.TAG_SCRIPT_DATA_NUM_1], EntityType.TARGET, true).Process(g, c, s, t, st);
                    int count = s[GameTag.TAG_SCRIPT_DATA_NUM_2];
                    for (int i = 0; i < count && !c.BoardZone.IsFull; i++)
                    {
                        var soul = (Minion)Entity.FromCard(c, Cards.FromId("ETC_522t"));
                        soul.AttackDamage = s[(GameTag)2889];
                        soul.Health = s[(GameTag)2919];
                        Generic.SummonBlock(g, soul, -1, s);
                    }
                })
            });
            cards["ETC_522t"] = new CardDef();
            cards["ETC_329"] = new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (!(s is Minion kangor)) return;
                    // A second deathrattle trigger after the swap must not move the card again:
                    // it is already in the hand, and swapping it onto the board would leave it
                    // in both zones.
                    if (kangor.Zone == c.HandZone) return;
                    Minion replacement = M74.RandomOf(g, c.HandZone.OfType<Minion>()
                        .Where(m => !(m is Location) && !ReferenceEquals(m, kangor)).ToList());
                    if (replacement == null) return;
                    bool onBoard = kangor.Zone == c.BoardZone;
                    if (!onBoard && c.BoardZone.IsFull) return;
                    if (onBoard) c.BoardZone.Remove(kangor);
                    c.HandZone.Remove(replacement);
                    replacement.HasLifeSteal = true;
                    Generic.SummonBlock(g, replacement, -1, s);
                    if (kangor.Zone == c.GraveyardZone) c.GraveyardZone.Remove(kangor);
                    kangor.Reset();
                    Generic.AddHandPhase(c, kangor);
                })
            });
            cards["ETC_350"] = Effect((g, c, s, t, st) =>
            {
                foreach (IPlayable minion in DifferentTypes(g, c.HandZone).ToArray())
                    M74.Enchant(g, s, minion, "ETC_350e");
            });
            cards["ETC_350e"] = new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(1)) });
        }
    }
}
