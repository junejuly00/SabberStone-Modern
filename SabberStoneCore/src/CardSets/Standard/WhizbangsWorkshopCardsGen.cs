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
    internal static class WhizbangsWorkshopCardsGen
    {
        private const GameTag ZarimiUsed = (GameTag)91800;
        internal const GameTag NemsyDemon = (GameTag)91801;
        private const GameTag GoldbeardCopy = (GameTag)91802;
        private const GameTag MapPick = (GameTag)91803;
        private const GameTag MapOther1 = (GameTag)91804;
        private const GameTag MapOther2 = (GameTag)91805;
        private const GameTag SpellstoneAttacks = (GameTag)91806;

        private static CardDef Effect(Action<Game, Controller, IEntity, IPlayable, TaskStack> action) =>
            new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, st) => action(g, c, s, t, st)) });
        private static bool Live(Minion m) => !m.IsDead && !m.ToBeDestroyed && !m.Untouchable;
        private static Trigger On(TriggerType type, TriggerSource source, Action<Game, Controller, IEntity, IPlayable, TaskStack> action) =>
            new Trigger(type) { TriggerSource = source, SingleTask = new CustomTask((g, c, s, t, st) => action(g, c, s, t, st)) };

        private static void AttackRandom(Game g, Controller c, IEntity creator, Minion minion)
        {
            if (minion == null || minion.Zone != c.BoardZone || !Live(minion) || minion.AttackDamage <= 0) return;
            ICharacter[] targets = M74.Row(c.Opponent).Where(Live).Cast<ICharacter>()
                .Concat(minion.CantAttackHeroes || c.Opponent.Hero.IsImmune ? Array.Empty<ICharacter>() : new ICharacter[] { c.Opponent.Hero }).ToArray();
            ICharacter target = M74.RandomOf(g, targets);
            if (target == null) return;
            Generic.AttackBlock(c, minion, target, true, false);
            c.NumOptionsPlayedThisTurn--;
        }

        private static void RandomSpells(Game g, Controller c, IEntity s, int count, bool expensive)
        {
            Func<Card, bool> predicate = card => Cards.CanGenerate(card) && !card.IsQuest && (!expensive || card.Cost >= 5);
            var cast = new CastRandomSpellTask(predicate);
            for (int i = 0; i < count && !c.Hero.IsDead && !c.Opponent.Hero.IsDead; i++) cast.Process(g, c, s, null);
        }

        private static Enchantment Marker(Game g, Controller c, IEntity s, string id, int number = 0)
        {
            Enchantment e = Enchantment.GetInstance(c, (IPlayable)s, c, Cards.FromId(id), number);
            e.Power.Aura?.Activate(e);
            e.Power.Trigger?.Activate(e);
            return e;
        }

        private static void OddMap(Game g, Controller c, IEntity s)
        {
            Card[] options = M64.DiscoverChoices(g, c, p => p.Type == CardType.MINION && p.IsRace(Race.BEAST) && p.ATK % 2 == 1);
            if (options.Length == 0) return;
            Generic.CreateChoiceCards(c, s, null, ChoiceType.GENERAL, ChoiceAction.HAND, options,
                new CustomTask((gg, cc, ss, selected, st) =>
                {
                    Enchantment e = Marker(gg, cc, ss, "TLC_824e");
                    e[MapPick] = selected.Id;
                    Card[] remaining = options.Where(card => card != selected.Card).ToArray();
                    if (remaining.Length > 0) e[MapOther1] = remaining[0].AssetId;
                    if (remaining.Length > 1) e[MapOther2] = remaining[1].AssetId;
                }));
        }

        internal static void AddAll(IDictionary<string, CardDef> cards)
        {
            cards["TLC_454"] = Effect((g, c, s, t, st) =>
            {
                Minion[] pool = M74.Row(c.Opponent).Where(Live).ToArray();
                if (pool.Length == 0) return;
				int kindred = M64.KindredCount(c, ((IPlayable)s).Card);
				int attack = kindred > 0 ? pool.Max(m => m.AttackDamage) : pool.Min(m => m.AttackDamage);
                Minion pick = M74.RandomOf(g, pool.Where(m => m.AttackDamage == attack).ToArray());
                pick.ToBeDestroyed = true;
            });
            cards["TLC_521"] = Effect((g, c, s, t, st) =>
            {
                var pool = c.Opponent.DeckZone.ToList();
                var offered = new List<IPlayable>();
                while (pool.Count > 0 && offered.Count < 3)
                {
                    IPlayable selected = M74.RandomOf(g, pool);
                    offered.Add(selected); pool.Remove(selected);
                }
                if (offered.Count == 0) return;
                Generic.CreateChoiceCards(c, s, offered, ChoiceType.GENERAL, ChoiceAction.STACK, offered.Select(p => p.Card).ToArray(),
                    new CustomTask((gg, cc, ss, pick, stack) =>
                    {
                        IPlayable selected = stack.Playables.FirstOrDefault(p => p.Card.Id == pick.Card.Id && p.Zone == cc.Opponent.DeckZone);
                        if (selected == null) return;
                        cc.Opponent.DeckZone.Remove(selected);
                        cc.Opponent.DeckZone.Add(selected);
                    }));
            });
            cards["TLC_824"] = Effect((g, c, s, t, st) => OddMap(g, c, s));
            cards["TLC_824e"] = new CardDef(new Power
            {
                Trigger = On(TriggerType.AFTER_PLAY_MINION, TriggerSource.FRIENDLY, (g, c, s, t, st) =>
                {
                    if (!(s is Enchantment e) || t?.Id != e[MapPick]) return;
                    Card[] remaining = new[] { e[MapOther1], e[MapOther2] }.Where(id => id > 0).Select(Cards.FromAssetId).ToArray();
                    e.Remove();
                    if (remaining.Length > 0) Generic.CreateChoiceCards(c, t, null, ChoiceType.GENERAL, ChoiceAction.HAND, remaining, null);
                })
            });
            cards["TLC_841"] = Effect((g, c, s, t, st) =>
            {
                foreach (Minion minion in c.HandZone.OfType<Minion>().ToArray())
                {
                    int position = minion.ZonePosition;
                    c.HandZone.Remove(minion); c.SetasideZone.Add(minion);
                    var jar = (Minion)Entity.FromCard(c, Cards.FromId("TLC_841t"));
                    jar[GameTag.DISPLAYED_CREATOR] = s.Id;
                    Enchantment e = Enchantment.GetInstance(c, (IPlayable)s, jar, Cards.FromId("TLC_841e"), minion.Id);
                    e.CapturedCard = minion.Card;
                    jar.HasDeathrattle = true;
                    c.HandZone.Add(jar, position);
                }
            });
            cards["TLC_841t"] = new CardDef();
            cards["TLC_841e"] = new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (t is Enchantment e && g.IdEntityDic.TryGetValue(e[GameTag.TAG_SCRIPT_DATA_NUM_1], out IPlayable original))
                        Generic.Copy(c, e, original, Zone.PLAY, copyNativeTags: true);
                })
            });
            cards["TOY_046"] = new CardDef(new Power
            {
                PowerTask = M63.Discover(card => card.Type == CardType.MINION && card.Cost == 4,
                    afterPick: new AddEnchantmentTask("TOY_046e", EntityType.TARGET))
            });
            cards["TOY_046e"] = new CardDef(new Power { Enchant = new Enchant(Effects.SetAttack(7), Effects.SetMaxHealth(7)) });
            cards["TOY_103"] = new CardDef(new Power
            {
                Trigger = On(TriggerType.AFTER_ATTACK, TriggerSource.SELF, (g, c, s, t, st) =>
                {
                    if (s is Minion m && Live(m) && g.CurrentEventData?.EventTarget is Minion victim && victim.IsDead)
                    { m.NumAttacksThisTurn = 0; m.IsExhausted = false; }
                })
            });
            cards["TOY_372"] = Effect((g, c, s, t, st) => RandomSpells(g, c, s, 5, !c.DeckZone.Any(p => p.Card.Type == CardType.MINION)));
            cards["TOY_383"] = Effect((g, c, s, t, st) =>
            {
                var dead = c.GraveyardZone.OfType<Minion>().Where(m => !(m is Location) && m.IsDead).Select(m => m.Card).ToList();
                for (int i = 0; i < 5 && dead.Count > 0; i++)
                {
                    Card selected = M74.RandomOf(g, dead); dead.Remove(selected);
                    IPlayable copy = Entity.FromCard(c, selected);
                    M74.Enchant(g, s, copy, "TOY_383e2");
                    Generic.ShuffleIntoDeck(c, s, copy);
                }
            });
            cards["TOY_383e2"] = new CardDef(new Power { Enchant = new Enchant(Effects.SetCost(0)) });
            cards["TOY_384"] = Effect((g, c, s, t, st) =>
            {
                Minion[] targets = M74.Row(c).Where(Live).ToArray();
                foreach (Minion minion in targets) minion.Silence();
                foreach (Minion minion in targets) M74.Enchant(g, s, minion, "TOY_384e");
            });
            cards["TOY_384e"] = new CardDef(new Power { Enchant = new Enchant(Effects.Attack_N(1), Effects.Health_N(2)) });
            cards["TOY_385"] = Effect((g, c, s, t, st) =>
            {
                if (c[ZarimiUsed] != 0 || c.PlayHistory.Take(c.PlayHistory.Count - 1).Count(e => e.SourceCard.IsRace(Race.DRAGON) && e.SourceCard.Type == CardType.MINION) < 8) return;
                c[ZarimiUsed] = 1;
                new ExtraTurnEffectTask().Process(g, c, s, t, st);
            });
            cards["TOY_387"] = Effect((g, c, s, t, st) =>
            {
                var dragons = c.DeckZone.Where(p => p.Card.Type == CardType.MINION && p.Card.IsRace(Race.DRAGON)).ToArray();
                if (dragons.Length == 0) return;
                int min = dragons.Min(p => p.Cost);
                M74.DrawWhere(g, c, p => p.Card.IsRace(Race.DRAGON) && p.Cost == min);
                dragons = c.DeckZone.Where(p => p.Card.Type == CardType.MINION && p.Card.IsRace(Race.DRAGON)).ToArray();
                if (dragons.Length == 0) return;
                int max = dragons.Max(p => p.Cost);
                M74.DrawWhere(g, c, p => p.Card.IsRace(Race.DRAGON) && p.Cost == max);
            });
            cards["TOY_511"] = new CardDef(new Power
            {
                Trigger = On(TriggerType.SUMMON, TriggerSource.FRIENDLY, (g, c, s, t, st) =>
                {
                    if (!(t is Minion pirate) || pirate == s || !pirate.Card.IsRace(Race.PIRATE) || pirate[GoldbeardCopy] > 0 || c.BoardZone.IsFull) return;
                    pirate[GoldbeardCopy] = 1;
                    Minion copy = (Minion)Generic.Copy(c, s, pirate, Zone.PLAY, copyNativeTags: true);
                    pirate[GoldbeardCopy] = 0;
                    if (copy == null) return;
                    AttackRandom(g, c, s, copy);
                    if (copy.Zone == c.BoardZone) copy.ToBeDestroyed = true;
                    g.DeathProcessingAndAuraUpdate();
                })
            });
            cards["TOY_522"] = new CardDef(new Power
            {
                Trigger = On(TriggerType.AFTER_ATTACK, TriggerSource.HERO, (g, c, s, t, st) =>
                {
                    if (c.BoardZone.IsFull) return;
                    var pirate = (Minion)Entity.FromCard(c, Cards.FromId("TOY_522t"));
                    Generic.SummonBlock(g, pirate, -1, s);
                    AttackRandom(g, c, s, pirate);
                })
            });
            cards["TOY_522t"] = new CardDef();
            cards["TOY_524"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    IPlayable demon = M74.DrawWhere(g, c, p => p.Card.Type == CardType.MINION && p.Card.IsRace(Race.DEMON));
                    s[NemsyDemon] = demon?.Id ?? 0;
                }),
                DeathrattleTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (!g.IdEntityDic.TryGetValue(s[NemsyDemon], out IPlayable drawn) || !(drawn is Minion demon) || demon.Zone != c.HandZone || c.BoardZone.IsFull) return;
                    c.HandZone.Remove(demon);
                    Generic.SummonBlock(g, demon, -1, s);
                    M63.AddToHand(c, s, s.Card);
                })
            });
            cards["TOY_606"] = new CardDef(new Power
            {
                DeathrattleTask = ComplexTask.Repeat(ComplexTask.DamageRandomTargets(1, EntityType.OP_MINIONS, 1), 8)
            });
            string[] stones = { "TOY_645", "TOY_645t", "TOY_645t1" };
            for (int i = 0; i < stones.Length; i++)
            {
                int rank = i;
                cards[stones[i]] = new CardDef(new Power
                {
                    PowerTask = new DrawTask(rank + 1),
                    Trigger = rank == 2 ? null : new Trigger(TriggerType.AFTER_ATTACK)
                    {
                        TriggerActivation = TriggerActivation.HAND,
                        TriggerSource = TriggerSource.HERO,
                        SingleTask = new CustomTask((g, c, s, t, st) =>
                        {
                            if (++s[SpellstoneAttacks] < 2) return;
                            s[SpellstoneAttacks] = 0;
                            Generic.ChangeEntityBlock(c, (IPlayable)s, Cards.FromId(stones[rank + 1]), false);
                        })
                    }
                });
            }
            cards["TOY_714"] = Effect((g, c, s, t, st) =>
            {
                int count = 1 + c.HandZone.Count(p => p.Card.Type == CardType.MINION && p.Card.IsRace(Race.DRAGON));
                for (int i = 0; i < count; i++)
                {
                    new DamageTask(1, EntityType.OP_MINIONS, true).Process(g, c, s, null, st);
                    g.DeathProcessingAndAuraUpdate();
                }
            });
            cards["TOY_800"] = new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } }, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (!(t is Character target)) return;
                    int damage = Generic.DamageCharFunc((IPlayable)s, target, 2, true);
                    if (damage > 0)
                    {
                        Enchantment marker = Marker(g, c, s, "TOY_800e1", damage);
                        new Aura(AuraType.HAND, Effects.ReduceCost(damage))
                        { RemoveTrigger = (TriggerType.PLAY_CARD, null) }.Activate(marker);
                    }
                })
            });
            cards["TOY_800e1"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END) { SingleTask = RemoveEnchantmentTask.Task }
            });
            cards["TOY_804"] = new CardDef(new Power
            {
                Aura = new AdaptiveCostEffect(p => p.Controller.CurrentSpellPower > 0 ? 3 : 0),
                PowerTask = new SummonTask("TOY_804t", 2)
            });
            cards["TOY_804t"] = new CardDef();
            cards["TOY_805"] = Effect((g, c, s, t, st) =>
            {
                foreach (Minion minion in c.DeckZone.OfType<Minion>().ToArray())
                {
                    M74.Enchant(g, s, minion, "TOY_805e");
                    M74.Enchant(g, s, minion, "TOY_805e2");
                }
            });
            cards["TOY_805e"] = new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(1)) });
            cards["TOY_805e2"] = new CardDef(new Power { Enchant = new Enchant(Effects.Attack_N(-1)) });
            cards["TOY_820"] = new CardDef(new Power
            {
                Trigger = On(TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t, st) =>
                {
                    if (!(s is Minion self)) return;
                    Minion pick = M74.RandomOf(g, M74.Row(c).Concat(M74.Row(c.Opponent)).Where(m => Live(m) && m.AttackDamage < self.AttackDamage).ToArray());
                    if (pick != null) pick.ToBeDestroyed = true;
                })
            });
            cards["TOY_827"] = Effect((g, c, s, t, st) =>
            {
                if (c.TrySpendCorpses(5) && !c.BoardZone.IsFull) Generic.Copy(c, s, (IPlayable)s, Zone.PLAY, copyNativeTags: true);
            });
            cards["TSC_054"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.SUMMON)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SabberStoneCore.Conditions.SelfCondition(p => p.Card.IsRace(Race.MECHANICAL)),
                    SingleTask = new EnqueueTask(3, ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1))
                }
            });
            cards["TSC_065"] = new CardDef();
            cards["TSC_073"] = new CardDef(new Power
            {
                Trigger = On(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t, st) =>
                {
                    if (t is Playable spell) Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, spell.PlayedCost, false);
                })
            });
            cards["TSC_074"] = new CardDef(new Power
            {
                Trigger = On(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t, st) =>
                {
                    if (!(s is Minion self) || t?.Card[GameTag.SPELL_SCHOOL] != 5 || g.CurrentEventData?.EventTarget != self) return;
                    var spell = (Spell)Entity.FromCard(c, t.Card);
                    Minion target = M74.RandomOf(g, M74.Row(c).Where(m => m != self && Live(m) && spell.IsValidPlayTarget(m)).ToArray());
                    if (target != null) Generic.CastSpell(c, g, spell, target, 0);
                })
            });
            foreach (string id in new[] { "TSC_609", "TSC_641", "TSC_643" })
            {
                string cardId = id;
                cards[id] = new CardDef(new Power
                {
                    Trigger = new Trigger(TriggerType.CAST_SPELL)
                    {
                        TriggerActivation = TriggerActivation.HAND, TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, st) => s[LoudTotemcarverCardsGen.HeldSpells]++)
                    },
                    PowerTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (s[LoudTotemcarverCardsGen.HeldSpells] < (cardId == "TSC_643" ? 1 : 3)) return;
                        if (cardId == "TSC_609")
                        {
                            for (int i = 0; i < 2; i++) if (!c.BoardZone.IsFull) Generic.Copy(c, s, (IPlayable)s, Zone.PLAY, copyNativeTags: true);
                        }
                        else if (cardId == "TSC_643") M63.Discover(card => card.Type == CardType.SPELL).Process(g, c, s, null, st);
                        else Generic.CreateChoiceCards(c, s, null, ChoiceType.GENERAL, ChoiceAction.HAND,
                            new[] { "TSC_641ta", "TSC_641tb", "TSC_641tc", "TSC_641td" }.Select(Cards.FromId).ToArray(), null);
                    })
                });
            }
            cards["TSC_641ta"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerActivation = TriggerActivation.HAND, TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (t == null || t.Card.Id == "TSC_641ta") return;
                        IPlayable copy = Generic.ChangeEntityBlock(c, (IPlayable)s, t.Card, true);
                        Effects.SetCost(1).ApplyTo(copy);
                    })
                }
            });
            cards["TSC_641tb"] = Effect((g, c, s, t, st) =>
            {
                Card colossal = M63.RandomCard(g, p => p.Type == CardType.MINION && p[GameTag.COLOSSAL] > 0);
                if (colossal == null) return;
                IPlayable added = M64.AddCopy(c, s, colossal);
                if (added != null) M74.Enchant(g, s, added, "TSC_641tde");
            });
            cards["TSC_641tc"] = new CardDef(new Power
            {
                Trigger = On(TriggerType.AFTER_CAST, TriggerSource.FRIENDLY, (g, c, s, t, st) =>
                {
                    Generic.DamageCharFunc((IPlayable)s, c.Opponent.Hero, 2, false);
                    if (s is Weapon weapon) weapon.Damage++;
                })
            });
            cards["TSC_641td"] = Effect((g, c, s, t, st) =>
            {
                for (int i = 0; i < 5; i++)
                {
                    Card spell = M63.RandomCard(g, p => p.Type == CardType.SPELL);
                    if (spell == null) break;
                    IPlayable added = Entity.FromCard(c, spell);
                    M74.Enchant(g, s, added, "TSC_641tde");
                    Generic.ShuffleIntoDeck(c, s, added);
                }
                new DrawTask(2).Process(g, c, s, null, st);
            });
            cards["TSC_641tde"] = new CardDef(new Power { Enchant = new Enchant(Effects.SetCost(1)) });
            cards["TSC_644"] = Effect((g, c, s, t, st) =>
            {
                if (!c.DeckZone.IsFull)
                {
                    IPlayable sunken = Entity.FromCard(c, Cards.FromId("TSC_644t"));
                    sunken[GameTag.DISPLAYED_CREATOR] = s.Id;
                    c.DeckZone.Add(sunken, 0);
                }
            });
            cards["TSC_644t"] = Effect((g, c, s, t, st) => { if (!c.BoardZone.IsFull) Generic.Copy(c, s, (IPlayable)s, Zone.PLAY, copyNativeTags: true); });
        }
    }
}
