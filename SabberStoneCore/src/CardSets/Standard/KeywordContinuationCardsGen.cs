// SPDX-License-Identifier: AGPL-3.0-or-later

#region copyright
// SabberStone, HearthSim card definitions.  continuation roots.
#endregion
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using SabberStoneCore.src.Loader;

namespace SabberStoneCore.CardSets.Standard
{
    /// <summary>
    /// Effect definitions for the frozen keyword-continuation roots.
    /// Metadata lives in AdditionalKeywordMetadata; this file only supplies executable powers.
    /// </summary>
    public static class KeywordContinuationCardsGen
    {
        public static void AddAll(IDictionary<string, CardDef> cards)
        {
            AddDredge(cards);
            AddManathirst(cards);
            AddCorrupt(cards);
            AddInfuse(cards);
            AddFinale(cards);
            AddForge(cards);
            AddQuickdraw(cards);
            AddFrenzy(cards);
            AddOverheal(cards);
        }

        private static CardDef Effect(ISimpleTask task)
            => new CardDef(new Power { PowerTask = task });

        private static CardDef Effect(ISimpleTask task, Trigger trigger)
            => new CardDef(new Power { PowerTask = task, Trigger = trigger });

        private static CardDef Targeted(ISimpleTask task, bool minion = false, bool enemy = false)
            => MultiKeywordCardsGen.Targeted(new Power { PowerTask = task }, minion, enemy);

        private static ISimpleTask Conditional(SelfCondition condition, ISimpleTask task)
            => ComplexTask.Create(new ConditionTask(EntityType.SOURCE, condition), new FlagTask(true, task));

        private static ISimpleTask Manathirst(int amount, ISimpleTask task)
            => Conditional(SelfCondition.Manathirst(amount), task);

        private static void AddDredge(IDictionary<string, CardDef> cards)
        {
            cards["TID_003"] = Effect(new DredgeTask(AfterDredge("TID_003")));
            cards["TID_099"] = Effect(new DredgeTask(AfterDredge("TID_099")));
            cards["TID_703"] = Effect(new DredgeTask(AfterDredge("TID_703")));
            cards["TSC_083"] = Effect(new DredgeTask(AfterDredge("TSC_083")));
            cards["TSC_086"] = Effect(new DredgeTask(AfterDredge("TSC_086")));
            cards["TSC_210"] = Effect(new DredgeTask(AfterDredge("TSC_210")));
            cards["TSC_642"] = Effect(new DredgeTask(AfterDredge("TSC_642")));
            cards["TSC_654"] = Effect(new DredgeTask(AfterDredge("TSC_654")));
            cards["TSC_753"] = Effect(new DredgeTask(AfterDredge("TSC_753")));
            cards["TSC_915"] = Effect(new DredgeTask());
            cards["TSC_925"] = Effect(ComplexTask.Create(
                new SummonTask("TSC_925t"), new DredgeTask(AfterDredge("TSC_925"))));
            cards["TSC_070"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    // The source is a weapon, while the native trigger listens
                    // for the controller's hero attack.  SELF would cast the
                    // Weapon to Minion inside Trigger.Activate.
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new DredgeTask(AfterDredge("TSC_070"))
                }
            });
        }

        private static ISimpleTask AfterDredge(string id)
            => new CustomTask((g, c, s, t, st) =>
            {
                if (t == null) return;
                // Something else may have drawn the card while the choice was pending (Moonlit Guidance).
                bool inDeck = t.Zone == c.DeckZone;
                switch (id)
                {
                    case "TID_003":
                        if (t.Card.IsRace(Race.MURLOC)) SummonSelected(g, c, s, t, 1, 2, 2);
                        break;
                    case "TID_099":
                        if (inDeck && t.Card.Type == CardType.MINION && t.Cost == 1 && t is Minion selected)
                        {
                            // Dredge leaves the selected object in the deck.  Move that
                            // object itself to play so hand/deck enchantments survive.
                            c.DeckZone.Remove(selected);
                            if (!c.BoardZone.IsFull) Generic.SummonBlock.Invoke(g, selected, -1, s);
                        }
                        break;
                    case "TID_703":
                        foreach (IPlayable p in c.BoardZone.GetAll().Concat(c.Opponent.BoardZone.GetAll()))
                            if (p is ICharacter ch) Generic.DamageCharFunc.Invoke((IPlayable)s, ch, t.Cost, true);
                        break;
                    case "TSC_070":
                        if (t.Card.IsRace(Race.BEAST)) Effects.ReduceCost(2).ApplyTo(t);
                        break;
                    case "TSC_083":
                        if (t.Card.Type == CardType.MINION && s is Minion sourceMinion)
                        {
                            Effects.Attack_N(sourceMinion.AttackDamage).ApplyTo(t);
                            Effects.Health_N(sourceMinion.Health).ApplyTo(t);
                        }
                        break;
                    case "TSC_086":
                        if (t.Card.IsRace(Race.PIRATE))
                        {
                            // The dredged Pirate and the weapon already equipped by
                            // the hero both receive the buff.  The dredged card is
                            // never equipped by this effect.
                            Effects.Attack_N(2).ApplyTo(t);
                            if (c.Hero.Weapon != null) Effects.Attack_N(2).ApplyTo(c.Hero.Weapon);
                        }
                        break;
                    case "TSC_210":
                        if (t.Card.Type == CardType.SPELL) Effects.ReduceCost(3).ApplyTo(t);
                        break;
                    case "TSC_642":
                        if (inDeck && t.Card.IsRace(Race.MECHANICAL))
                        {
                            c.DeckZone.Remove(t);
                            Generic.AddHandPhase.Invoke(c, t);
                        }
                        break;
                    case "TSC_654":
                        if (inDeck && t.Cost <= c.RemainingMana)
                        {
                            c.DeckZone.Remove(t);
                            Generic.AddHandPhase.Invoke(c, t);
                        }
                        break;
                    case "TSC_753":
                        if (t.Card.IsRace(Race.MURLOC)) t[GameTag.CARD_COSTS_HEALTH] = 1;
                        break;
                    case "TSC_925":
                        if (t.Card.IsRace(Race.MURLOC)) new SummonTask("TSC_925t").Process(g, c, s, t, st);
                        break;
                }
            });

        private static void SummonSelected(Game g, Controller c, IEntity source, IPlayable selected, int amount,
            int attack = -1, int health = -1)
        {
            if (selected.Card.Type != CardType.MINION || c.BoardZone.IsFull) return;
            for (int i = 0; i < amount && !c.BoardZone.IsFull; i++)
            {
                Minion copy = Entity.FromCard(c, selected.Card) as Minion;
                if (copy != null)
                {
                    if (attack >= 0) copy.AttackDamage = attack;
                    if (health >= 0) copy.Health = health;
                    Generic.SummonBlock.Invoke(g, copy, -1, source);
                }
            }
        }

        private static void AddManathirst(IDictionary<string, CardDef> cards)
        {
            cards["NX2_005"] = Effect(Manathirst(8, BuffSource(4, 4)));
            cards["NX2_005t"] = Effect(Manathirst(8, BuffSource(4, 4)));
            cards["NX2_015"] = Effect(SummonBeastFromDeck(true));
            cards["RLK_209"] = Effect(ComplexTask.Create(
                Manathirst(6, new SetGameTagTask(GameTag.LIFESTEAL, 1, EntityType.SOURCE)),
                new DamageTask(1, EntityType.ENEMIES)));
            cards["RLK_222"] = Effect(ComplexTask.Create(
                new AddCardTo("RLK_222t1", EntityType.HAND),
                Manathirst(5, new DamageTask(2, EntityType.OP_HERO))));
            cards["RLK_222t1"] = Effect(ComplexTask.Create(
                new AddCardTo("RLK_222t2", EntityType.HAND),
                Manathirst(8, new ArmorTask(5))));
            cards["RLK_222t2"] = Effect(ComplexTask.Create(
                new CustomTask((g, c, s, t, st) =>
                {
                    // Manathirst(10) replaces the seven damage; it is not an
                    // additional second split-damage event.
                    if (s is IPlayable playable && SelfCondition.Manathirst(10).Eval(playable))
                        RandomSplitDamage(14).Process(g, c, s, t, st);
                    else
                        RandomSplitDamage(7).Process(g, c, s, t, st);
                })));
            cards["RLK_601"] = Effect(ComplexTask.Create(
                ComplexTask.DrawFromDeck(1, SelfCondition.IsMinion,
                    new SelfCondition(p => p is Minion m && m.HasTaunt)),
                Manathirst(7, new CustomTask((g, c, s, t, st) =>
                {
                    foreach (IPlayable p in st?.Playables ?? Array.Empty<IPlayable>())
                        if (p is Minion m) { Effects.Attack_N(m.AttackDamage).ApplyTo(m); Effects.Health_N(m.Health).ApplyTo(m); }
                }))));
            cards["RLK_804"] = Targeted(DamageAndDraw(2, 6), minion: true);
            cards["RLK_960"] = Effect(SummonGuards());
        }

        private static ISimpleTask BuffSource(int attack, int health)
            => new CustomTask((g, c, s, t, st) =>
            {
                if (s is Minion m) { Effects.Attack_N(attack).ApplyTo(m); Effects.Health_N(health).ApplyTo(m); }
            });

        private static ISimpleTask SummonBeastFromDeck(bool duplicateIfActive)
            => new CustomTask((g, c, s, t, st) =>
            {
                IPlayable[] pool = c.DeckZone.GetAll().Where(p => p.Card.IsRace(Race.BEAST)).ToArray();
                if (pool.Length == 0 || c.BoardZone.IsFull) return;

                // Discover presents three distinct cards from the complete eligible
                // deck pool.  ChoicePick's SUMMON path consumes the selected deck
                // object, preserving its current enchantments and cost.
                var choices = pool.OrderBy(_ => g.Random.Next()).Take(Math.Min(3, pool.Length)).ToArray();
                var choice = new Choice(c)
                {
                    ChoiceType = ChoiceType.GENERAL,
                    ChoiceAction = ChoiceAction.SUMMON,
                    Choices = choices.Select(p => p.Id).ToList(),
                    SourceId = s.Id,
                    AfterChooseTask = duplicateIfActive
                        ? new CustomTask((g2, c2, s2, t2, st2) =>
                        {
                            if (!SelfCondition.Manathirst(10).Eval((IPlayable)s2) || c2.BoardZone.IsFull || t2 == null) return;
                            Generic.Copy(c2, s2, t2, Zone.PLAY);
                        })
                        : null
                };
                if (c.Choice != null)
                {
                    Choice next = c.Choice;
                    while (next.NextChoice != null) next = next.NextChoice;
                    next.NextChoice = choice;
                }
                else c.Choice = choice;
            });

        private static ISimpleTask RandomSplitDamage(int amount)
            => new CustomTask((g, c, s, t, st) =>
            {
                for (int i = 0; i < amount; i++)
                {
                    ICharacter[] enemies = c.Opponent.BoardZone.GetAll()
                        .Where(m => !m.ToBeDestroyed).Cast<ICharacter>()
                        .Concat(new[] { c.Opponent.Hero })
                        .Where(character => !character.ToBeDestroyed).ToArray();
                    if (enemies.Length == 0) break;
                    g.OnRandomHappened(true);
                    Generic.DamageCharFunc.Invoke((IPlayable)s,
                        enemies[g.Random.Next(enemies.Length)], 1, false);
                }
            });

        private static ISimpleTask RandomDamageMinions(int amount)
            => new CustomTask((g, c, s, t, st) =>
            {
                // The native effect is five spell-damage pings plus the
                // controller's Spell Damage bonus, split among enemy minions.
                for (int i = 0; i < amount + c.CurrentSpellPower; i++)
                {
                    Minion[] enemies = c.Opponent.BoardZone.GetAll()
                        .Where(m => !m.ToBeDestroyed).ToArray();
                    if (enemies.Length == 0) break;
                    g.OnRandomHappened(true);
                    enemies[g.Random.Next(enemies.Length)].TakeDamage((IPlayable)s, 1);
                }
            });

        private static ISimpleTask DamageAndDraw(int amount, int threshold)
            => new CustomTask((g, c, s, t, st) =>
            {
                if (!(s is IPlayable source) || !(t is ICharacter target)) return;
                int dealt = Generic.DamageCharFunc.Invoke(source, target, amount, true);
                if (dealt > 0 && SelfCondition.Manathirst(threshold).Eval(source))
                    new DrawTask(dealt).Process(g, c, s, t, st);
            });

        private static ISimpleTask SummonGuards()
            => new CustomTask((g, c, s, t, st) =>
            {
                var summoned = new List<Minion>(2);
                for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                {
                    Minion guard = Entity.FromCard(c, Cards.FromId("RLK_960t")) as Minion;
                    if (guard == null) continue;
                    Generic.SummonBlock.Invoke(g, guard, -1, s);
                    summoned.Add(guard);
                }
                if (SelfCondition.Manathirst(6).Eval((IPlayable)s))
                    foreach (Minion guard in summoned)
                    {
                        Effects.Attack_N(1).ApplyTo(guard);
                        Effects.Health_N(2).ApplyTo(guard);
                    }
            });

        private static void AddFrenzy(IDictionary<string, CardDef> cards)
        {
            cards["BAR_020"] = Effect(null, MultiKeywordCardsGen.Frenzy(
                ComplexTask.Create(
                    new RandomTask(1, EntityType.ENEMIES),
                    new AttackTask(EntityType.SOURCE, EntityType.STACK))));
            cards["BAR_031"] = Effect(null, MultiKeywordCardsGen.Frenzy(new CustomTask((g, c, s, t, st) =>
            {
                if (s is Minion source)
                {
                    Minion copy = Entity.FromCard(c, source.Card) as Minion;
                    if (copy != null)
                    {
                        // Carry only BAR_031's permanent generation count.
                        // Ordinary attack/health enchantments on the source do
                        // not become part of the shuffled Raptor's lineage.
                        const GameTag lineageTag = GameTag.TAG_SCRIPT_DATA_NUM_2;
                        int generation = source[lineageTag] + 1;
                        copy[lineageTag] = generation;
                        copy.AttackDamage = copy.Card.ATK + 2 * generation;
                        copy.BaseHealth = copy.Card.Health + generation;
                        copy.Health = copy.BaseHealth;
                        Generic.ShuffleIntoDeck.Invoke(c, s, copy);
                    }
                }
            })));
        }

        private static void AddOverheal(IDictionary<string, CardDef> cards)
        {
            cards["CS3_014"] = Effect(null, new Trigger(TriggerType.OVERHEAL)
            {
                TriggerSource = TriggerSource.SELF,
                SingleTask = new DrawTask(1)
            });
        }

        private static CardDef CorruptCard(ISimpleTask task, string form, bool minion = false, bool enemy = false)
            => MultiKeywordCardsGen.Targeted(new Power
            {
                PowerTask = task,
                Trigger = MultiKeywordCardsGen.Corrupt(form)
            }, minion, enemy, true);

        private static void AddCorrupt(IDictionary<string, CardDef> cards)
        {
            cards["DMF_054"] = Effect(CorruptDrawMinion(false), MultiKeywordCardsGen.Corrupt("DMF_054t"));
            cards["DMF_054t"] = Effect(CorruptDrawMinion(true));

            cards["DMF_061"] = new CardDef(new Power
            {
                Trigger = MultiKeywordCardsGen.Corrupt("DMF_061t"),
                PowerTask = null
            });
            cards["DMF_061a"] = Effect(new DrawTask(1));
            cards["DMF_061b"] = Effect(new SummonTask("DMF_061t2"));
            cards["DMF_061t"] = Effect(ComplexTask.Create(new SummonTask("DMF_061t2"), new DrawTask(1)));

            cards["DMF_082"] = new CardDef(new Power
            {
                Aura = new Aura(AuraType.BOARD_EXCEPT_SOURCE,
                    new Effect(GameTag.ATK, EffectOperator.ADD, 1)),
                Trigger = MultiKeywordCardsGen.Corrupt("DMF_082t")
            });
            cards["DMF_082t"] = new CardDef(new Power
            {
                Aura = new Aura(AuraType.BOARD_EXCEPT_SOURCE,
                    new Effect(GameTag.ATK, EffectOperator.ADD, 1))
            });
            cards["DMF_090"] = Effect(HandBeastBuff(1, 1), MultiKeywordCardsGen.Corrupt("DMF_090t"));
            cards["DMF_090t"] = Effect(HandBeastBuff(2, 2));

            cards["DMF_118"] = Effect(RemoveTopCards(false), MultiKeywordCardsGen.Corrupt("DMF_118t"));
            cards["DMF_118t"] = Effect(RemoveTopCards(true));
            cards["DMF_163"] = Effect(SummonCopies("DMF_163", 2), MultiKeywordCardsGen.Corrupt("DMF_163t"));
            cards["DMF_163t"] = Effect(SummonCopies("DMF_163t", 7));
            cards["DMF_244"] = Effect(new SummonTask("CS2_101t", 3), MultiKeywordCardsGen.Corrupt("DMF_244t"));
            cards["DMF_244t"] = Effect(new SummonTask("CS2_101t", 5));
            cards["DMF_248"] = Effect(null, MultiKeywordCardsGen.Corrupt("DMF_248t"));
            // The corrupted card is a weapon form.  Keep an executable power
            // so Corrupt can admit the form; the play pipeline equips the
            // resulting weapon entity and must remain the only equip path;
            // a second WeaponTask would create a duplicate.
            cards["DMF_248t"] = Effect(new CustomTask((g, c, s, t, st) => { }));
            cards["DMF_526"] = Effect(CorruptDrawRush(false), MultiKeywordCardsGen.Corrupt("DMF_526a"));
            cards["DMF_526a"] = Effect(CorruptDrawRush(true));
            cards["DMF_703"] = Effect(new SummonTask("DMF_703t2"), MultiKeywordCardsGen.Corrupt("DMF_703t"));
            cards["DMF_703t"] = Effect(new SummonTask("DMF_703t2", 2));

            cards["WON_064"] = CorruptCard(new DestroyTask(EntityType.TARGET), "WON_064ts", minion: true);
            cards["WON_064"].TargetingPredicate = target => target.AttackDamage == 4;
            cards["WON_064ts"] = Effect(new CustomTask((g, c, s, t, st) =>
            {
                foreach (Minion m in c.BoardZone.GetAll().Concat(c.Opponent.BoardZone.GetAll())
                    .Where(m => m.AttackDamage == 4).ToList()) m.Destroy();
            }));

            cards["YOP_003"] = Effect(ShuffleSoulFragments(false), MultiKeywordCardsGen.Corrupt("YOP_003t"));
            cards["YOP_003t"] = Effect(ShuffleSoulFragments(true));
            cards["YOP_011"] = Effect(null, MultiKeywordCardsGen.Corrupt("YOP_011t"));
            cards["YOP_011t"] = Effect(new SetGameTagTask(GameTag.LIFESTEAL, 1, EntityType.SOURCE));
            cards["YOP_015e"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Attack_N(2))
            });
            cards["YOP_015"] = CorruptCard(new AddEnchantmentTask("YOP_015e", EntityType.TARGET), "YOP_015t", minion: true);
            cards["YOP_015t"] = CorruptCard(ComplexTask.Create(
                new AddEnchantmentTask("YOP_015e", EntityType.TARGET),
                new AddEnchantmentTask("YOP_015e", EntityType.WEAPON)), "YOP_015t", minion: true);
        }

        private static ISimpleTask CorruptDrawMinion(bool reduce)
            => ComplexTask.Create(
                ComplexTask.DrawFromDeck(1, SelfCondition.IsMinion),
                new CustomTask((g, c, s, t, st) =>
                {
                    if (!reduce) return;
                    foreach (IPlayable p in st?.Playables ?? Array.Empty<IPlayable>()) Effects.ReduceCost(2).ApplyTo(p);
                }));

        private static ISimpleTask StatueBuff(bool corrupt)
            => new CustomTask((g, c, s, t, st) =>
            {
                foreach (Minion m in c.BoardZone.Where(m => m != s)) Effects.Attack_N(1).ApplyTo(m);
                if (corrupt && s is Minion statue) Effects.Attack_N(4).ApplyTo(statue);
            });

        private static ISimpleTask HandBeastBuff(int attack, int health)
            => new CustomTask((g, c, s, t, st) =>
            {
                foreach (Minion m in c.HandZone.Where(m => m.Card.IsRace(Race.BEAST)))
                { Effects.Attack_N(attack).ApplyTo(m); Effects.Health_N(health).ApplyTo(m); }
            });

        private static ISimpleTask RemoveTopCards(bool opponent)
            => new CustomTask((g, c, s, t, st) =>
            {
                DeckZone deck = (opponent ? c.Opponent : c).DeckZone;
                for (int i = 0; i < 5 && deck.Count > 0; i++) deck.Remove(deck[deck.Count - 1]);
            });

        private static ISimpleTask SummonCopies(string id, int amount)
            => new SummonTask(id, amount);

        private static ISimpleTask CorruptDrawRush(bool buff)
            => ComplexTask.Create(
                ComplexTask.DrawFromDeck(1, new SelfCondition(p => p is Minion m && m.IsRush)),
                new CustomTask((g, c, s, t, st) =>
                {
                    if (!buff) return;
                    foreach (IPlayable p in st?.Playables ?? Array.Empty<IPlayable>())
                        if (p is Minion m) { Effects.Attack_N(2).ApplyTo(m); Effects.Health_N(1).ApplyTo(m); }
                }));

        private static ISimpleTask ShuffleSoulFragments(bool draw)
            => draw
                ? ComplexTask.Create(new AddCardTo("SCH_307t", EntityType.DECK, 2), new DrawTask(1))
                : new AddCardTo("SCH_307t", EntityType.DECK, 2);

        private static CardDef Infused(ISimpleTask task, int count, string form, bool minion = false, bool enemy = false)
            => MultiKeywordCardsGen.Targeted(new Power
            {
                PowerTask = task,
                Trigger = MultiKeywordCardsGen.Infuse(count, form)
            }, minion, enemy, true);

        private static void AddInfuse(IDictionary<string, CardDef> cards)
        {
            cards["MAW_003"] = Effect(new DiscoverTask(DiscoverType.BASIC_TOTEM),
                MultiKeywordCardsGen.Infuse(3, "MAW_003t"));
            cards["MAW_003t"] = Effect(BasicTotems(true));

            Trigger shadeTrigger = new Trigger(TriggerType.AFTER_ATTACK)
            {
                TriggerSource = TriggerSource.SELF,
                SingleTask = BuffOtherBeasts()
            };
            cards["MAW_009"] = Effect(null, new MultiTrigger(MultiKeywordCardsGen.Infuse(3, "MAW_009t"), shadeTrigger));
            cards["MAW_009t"] = Effect(null, shadeTrigger);

            cards["MAW_033"] = Infused(new DestroyTask(EntityType.TARGET), 7, "MAW_033t", minion: true, enemy: true);
            cards["MAW_033t"] = Targeted(new ControlTask(EntityType.TARGET), minion: true, enemy: true);
            cards["NX2_005"] = new CardDef(new Power
            {
                PowerTask = Manathirst(8, BuffSource(4, 4)),
                ComboTask = ComplexTask.Create(BuffSource(2, 2), Manathirst(8, BuffSource(4, 4))),
                Trigger = MultiKeywordCardsGen.Infuse(2, "NX2_005t")
            });
            cards["NX2_005t"] = new CardDef(new Power
            {
                PowerTask = Manathirst(8, BuffSource(4, 4)),
                ComboTask = ComplexTask.Create(BuffSource(2, 2), Manathirst(8, BuffSource(4, 4)))
            });

            cards["REV_017"] = Infused(Devour(false), 5, "REV_017t", minion: true, enemy: true);
            cards["REV_017t"] = Targeted(Devour(true), minion: true, enemy: true);
            cards["REV_244"] = Effect(new SummonCopyTask(EntityType.SOURCE), MultiKeywordCardsGen.Infuse(3, "REV_244t"));
            cards["REV_244t"] = Effect(ComplexTask.Repeat(
                new SummonCopyTask(EntityType.SOURCE), 2));
            cards["REV_252"] = Effect(DestroyWeakMinions(3), MultiKeywordCardsGen.Infuse(3, "REV_252t"));
            cards["REV_252t"] = Effect(DestroyWeakMinions(6));
            cards["REV_336"] = Effect(new SummonTask("REV_336t2", 2), MultiKeywordCardsGen.Infuse(5, "REV_336t4"));
            cards["REV_336t4"] = Effect(new SummonTask("REV_336t3", 2));
            cards["REV_350"] = Effect(SummonBats(false), MultiKeywordCardsGen.Infuse(3, "REV_350t2"));
            cards["REV_350t2"] = Effect(SummonBats(true));

            Trigger cleaveTrigger = new Trigger(TriggerType.AFTER_ATTACK)
            {
                TriggerSource = TriggerSource.SELF,
                Condition = SelfCondition.IsEventTargetIs(CardType.MINION),
                SingleTask = ComplexTask.Create(
                    new IncludeAdjacentTask(EntityType.EVENT_TARGET),
                    new GetGameTagTask(GameTag.ATK, EntityType.SOURCE),
                    new DamageNumberTask(EntityType.STACK))
            };
            // Base form only carries Infuse.  The cleave trigger belongs to
            // the infused form; attaching it to the base makes every attack
            // cleave even before the threshold is reached.
            cards["REV_352"] = Effect(null, MultiKeywordCardsGen.Infuse(3, "REV_352t"));
            cards["REV_352t"] = Effect(null, cleaveTrigger);
            cards["REV_353"] = Effect(SummonCompanions(1), MultiKeywordCardsGen.Infuse(4, "REV_353t"));
            cards["REV_353t"] = Effect(SummonCompanions(2),
                MultiKeywordCardsGen.Infuse(8, "REV_353t2"));
            cards["REV_353t2"] = Effect(SummonCompanions(3));
            cards["REV_835"] = Effect(ResurrectImps(false), MultiKeywordCardsGen.Infuse(5, "REV_835t"));
            cards["REV_835t"] = Effect(ResurrectImps(true));
            cards["REV_933"] = new CardDef(new Power
            {
                Trigger = HeroAfterAttackBuff(1, 2),
                PowerTask = null
            });
            cards["REV_933"].Power.Trigger = new MultiTrigger(
                MultiKeywordCardsGen.Infuse(2, "REV_933t"), HeroAfterAttackBuff(1, 2));
            cards["REV_933t"] = Effect(null, HeroAfterAttackBuff(2, 2));
            cards["REV_935"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = ComplexTask.SummonRandomBasicTotem
                }
            });
            cards["REV_935"].Power.Trigger = new MultiTrigger(
                MultiKeywordCardsGen.Infuse(2, "REV_935t"),
                cards["REV_935"].Power.Trigger);
            cards["REV_935t"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = ComplexTask.Repeat(ComplexTask.SummonRandomBasicTotem, 2)
                }
            });
            cards["REV_938"] = Effect(ComplexTask.DrawFromDeck(1, SelfCondition.IsSpell),
                MultiKeywordCardsGen.Infuse(2, "REV_938t"));
            cards["REV_938t"] = Effect(ComplexTask.Create(
                ComplexTask.DrawFromDeck(1, SelfCondition.IsSpell),
                new CopyTask(EntityType.STACK, Zone.HAND, 1, addToStack: true)));
            cards["REV_958"] = Effect(SummonRecruits(false), MultiKeywordCardsGen.Infuse(3, "REV_958t"));
            cards["REV_958t"] = Effect(SummonRecruits(true));
        }

        private static ISimpleTask BasicTotems(bool all)
            => new CustomTask((g, c, s, t, st) =>
            {
                string[] ids = { "CS2_050", "CS2_051", "CS2_052", "NEW1_009" };
                int count = all ? ids.Length : 1;
                for (int i = 0; i < count && !c.BoardZone.IsFull; i++)
                {
                    Minion m = Entity.FromCard(c, Cards.FromId(ids[i])) as Minion;
                    if (m != null) Generic.SummonBlock.Invoke(g, m, -1, s);
                }
            });

        private static ISimpleTask Devour(bool includeNeighbors)
            => new CustomTask((g, c, s, t, st) =>
            {
                if (!(s is Minion consumer) || !(t is Minion selected)) return;
                // A play trigger can kill or bounce the chosen minion before the battlecry resolves.
                if (selected.Zone is not BoardZone) return;
                var victims = new List<Minion> { selected };
                if (includeNeighbors) victims.AddRange(selected.GetAdjacentMinions());
                foreach (Minion victim in victims.Distinct().ToList())
                {
                    if (victim.ToBeDestroyed) continue;
                    Effects.Attack_N(victim.AttackDamage).ApplyTo(consumer);
                    Effects.Health_N(victim.BaseHealth).ApplyTo(consumer);
                    victim.Destroy();
                }
            });

        private static ISimpleTask SummonBats(bool buff)
            => new CustomTask((g, c, s, t, st) =>
            {
                var summoned = new List<Minion>(2);
                for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                {
                    Minion bat = Entity.FromCard(c, Cards.FromId("REV_350t")) as Minion;
                    if (bat == null) continue;
                    Generic.SummonBlock.Invoke(g, bat, -1, s);
                    summoned.Add(bat);
                }
                if (!buff) return;
                foreach (Minion bat in summoned)
                {
                    Effects.Attack_N(1).ApplyTo(bat);
                    Effects.Health_N(2).ApplyTo(bat);
                }
            });

        private static ISimpleTask SummonCompanions(int amount)
            => new CustomTask((g, c, s, t, st) =>
            {
                var pool = new List<string> { "REV_353t3", "REV_353t4", "REV_353t5" };
                g.OnRandomHappened(true);
                for (int i = 0; i < amount && pool.Count > 0 && !c.BoardZone.IsFull; i++)
                {
                    int index = g.Random.Next(pool.Count);
                    string id = pool[index];
                    pool.RemoveAt(index);
                    Minion companion = Entity.FromCard(c, Cards.FromId(id)) as Minion;
                    if (companion != null) Generic.SummonBlock.Invoke(g, companion, -1, s);
                }
            });

        private static ISimpleTask ResurrectImps(bool buff)
            => new CustomTask((g, c, s, t, st) =>
            {
                IPlayable[] pool = c.GraveyardZone.GetAll()
                    .Where(p => p is Minion dead && dead.IsDead && IsImp(dead))
                    .OrderBy(_ => g.Random.Next()).Take(4).ToArray();
                var summoned = new List<Minion>(pool.Length);
                foreach (IPlayable dead in pool)
                {
                    if (c.BoardZone.IsFull) break;
                    if (Generic.Copy(c, s, dead, Zone.PLAY) is Minion minion) summoned.Add(minion);
                }
                if (!buff) return;
                foreach (Minion imp in c.BoardZone.Where(IsImp).ToList())
                {
                    Effects.Attack_N(2).ApplyTo(imp);
                    Effects.Health_N(2).ApplyTo(imp);
                }
            });

        private static bool IsImp(IPlayable playable)
            => playable.Card[(GameTag)1965] > 0;

        private static Trigger HeroAfterAttackBuff(int attack, int health)
            => new Trigger(TriggerType.AFTER_ATTACK)
            {
                TriggerSource = TriggerSource.HERO,
                SingleTask = new CustomTask((g, c, s, t, st) =>
                {
                    foreach (Minion minion in c.BoardZone.Where(m => m.Damage > 0).ToList())
                    {
                        Effects.Attack_N(attack).ApplyTo(minion);
                        Effects.Health_N(health).ApplyTo(minion);
                    }
                })
            };

        private static ISimpleTask SummonRecruits(bool buff)
            => new CustomTask((g, c, s, t, st) =>
            {
                var summoned = new List<Minion>(2);
                for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                {
                    Minion recruit = Entity.FromCard(c, Cards.FromId("CS2_101t")) as Minion;
                    if (recruit == null) continue;
                    Generic.SummonBlock.Invoke(g, recruit, -1, s);
                    summoned.Add(recruit);
                }
                if (!buff) return;
                foreach (Minion recruit in summoned)
                {
                    Effects.Attack_N(2).ApplyTo(recruit);
                    recruit.HasDivineShield = true;
                }
            });

        private static ISimpleTask BuffOtherBeasts()
            => new CustomTask((g, c, s, t, st) =>
            {
                foreach (Minion m in c.BoardZone.Where(m => m != s && m.Card.IsRace(Race.BEAST)))
                { Effects.Attack_N(2).ApplyTo(m); Effects.Health_N(2).ApplyTo(m); }
            });

        private static ISimpleTask DestroyWeakMinions(int maxAttack)
            => new CustomTask((g, c, s, t, st) =>
            {
                foreach (Minion m in c.BoardZone.GetAll().Concat(c.Opponent.BoardZone.GetAll())
                    .Where(m => m.AttackDamage <= maxAttack).ToList()) m.Destroy();
            });

        private static void AddFinale(IDictionary<string, CardDef> cards)
        {
            cards["DEEP_029"] = Effect(MultiKeywordCardsGen.Finale(RandomDamagePerManaCrystal()));
            cards["ETC_205"] = Effect(ComplexTask.Create(
                ComplexTask.DrawFromDeck(3, SelfCondition.IsSpell),
                MultiKeywordCardsGen.Finale(DiscoverCopiesFromStack())));
            cards["ETC_318"] = Effect(ComplexTask.Create(
                SummonFromDeck(2, 1),
                MultiKeywordCardsGen.Finale(SummonFromDeck(1, 1))));
            cards["ETC_338"] = MultiKeywordCardsGen.Targeted(new Power
            {
                PowerTask = ComplexTask.Create(
                    new CopyTask(EntityType.TARGET, Zone.HAND),
                    MultiKeywordCardsGen.Finale(new CustomTask((g, c, s, t, st) =>
                    {
                        if (t is Minion target)
                        {
                            Effects.Attack_N(1).ApplyTo(target);
                            Effects.Health_N(2).ApplyTo(target);
                        }
                        IPlayable copy = c.HandZone.LastOrDefault(p => p.Card.Id == ((IPlayable)t)?.Card.Id);
                        if (copy is Minion copyMinion)
                        {
                            Effects.Attack_N(1).ApplyTo(copyMinion);
                            Effects.Health_N(2).ApplyTo(copyMinion);
                        }
                    })))
            }, true, false);
            cards["ETC_369"] = Effect(ComplexTask.Create(
                new HealTask(8, EntityType.HERO),
                MultiKeywordCardsGen.Finale(new SummonTask("ETC_369t"))));
            cards["ETC_376"] = Effect(ComplexTask.Create(
                ComplexTask.DrawFromDeck(2, new SelfCondition(p => p.Cost >= 6)),
                MultiKeywordCardsGen.Finale(new CustomTask((g, c, s, t, st) =>
                {
                    foreach (IPlayable p in st?.Playables ?? Array.Empty<IPlayable>()) Effects.ReduceCost(1).ApplyTo(p);
                }))));
            cards["ETC_541"] = Effect(ComplexTask.Create(
                ReplaceDeckWithOpponent(),
                MultiKeywordCardsGen.Finale(new DrawTask(1))));
            cards["ETC_542"] = Effect(MultiKeywordCardsGen.Finale(ForceEnemyAttacks()));
            cards["ETC_831"] = Effect(ArmNextBeast());
        }

        private static ISimpleTask RandomDamagePerManaCrystal()
            => new CustomTask((g, c, s, t, st) =>
            {
                for (int i = 0; i < c.BaseMana; i++)
                {
                    ICharacter[] enemies = c.Opponent.BoardZone.GetAll()
                        .Where(m => !m.ToBeDestroyed).Cast<ICharacter>()
                        .Concat(new[] { c.Opponent.Hero })
                        .Where(character => !character.ToBeDestroyed).ToArray();
                    if (enemies.Length == 0) break;
                    ICharacter target = enemies[g.Random.Next(enemies.Length)];
                    Generic.DamageCharFunc.Invoke((IPlayable)s, target, 1, false);
                }
            });

        private static ISimpleTask DiscoverCopiesFromStack()
            => new CustomTask((g, c, s, t, st) =>
            {
                Card[] drawnSpells = (st?.Playables ?? Array.Empty<IPlayable>())
                    .Where(p => p.Card.Type == CardType.SPELL)
                    .Select(p => p.Card).Distinct().ToArray();
                if (drawnSpells.Length == 0) return;
                Generic.CreateChoiceCards.Invoke(c, s, null, ChoiceType.GENERAL,
                    ChoiceAction.HAND, drawnSpells, null);
            });

        private static ISimpleTask ForceEnemyAttacks()
            => new CustomTask((g, c, s, t, st) =>
            {
                if (!(s is ICharacter attacker)) return;
                EventMetaData saved = g.CurrentEventData;
                try
                {
                    foreach (Minion enemy in c.Opponent.BoardZone.GetAll().ToList())
                    {
                        if (attacker.ToBeDestroyed || enemy.ToBeDestroyed) break;
                        Generic.AttackBlock.Invoke(c.Opponent, enemy, attacker, true, false);
                    }
                }
                finally
                {
                    // Forced attacks run inside the play event.  Preserve its
                    // source so PlayMinion can finish without a null event.
                    g.CurrentEventData = saved;
                }
            });

        private static ISimpleTask ArmNextBeast()
            => new CustomTask((g, c, s, t, st) =>
            {
                if (!(s is Playable source) || !source.WasFinale) return;
                var trigger = new Trigger(TriggerType.SUMMON)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p is Minion m && m.IsRace(Race.BEAST)),
                    RemoveAfterTriggered = true,
                    SingleTask = new CustomTask((g2, c2, s2, t2, st2) =>
                    {
                        if (t2 is Minion beast)
                        {
                            Effects.Attack_N(1).ApplyTo(beast);
                            Effects.Health_N(1).ApplyTo(beast);
                        }
                    })
                };
                trigger.Activate(c.Hero, asAncillary: true);
            });

        private static ISimpleTask SummonFromDeck(int amount, int cost)
            => new CustomTask((g, c, s, t, st) =>
            {
                IPlayable[] selected = c.DeckZone.GetAll()
                    .Where(p => p is Minion && p.Cost == cost)
                    .OrderBy(_ => g.Random.Next()).Take(amount).ToArray();
                foreach (IPlayable p in selected)
                {
                    if (c.BoardZone.IsFull) break;
                    Minion minion = c.DeckZone.Remove(p) as Minion;
                    if (minion != null) Generic.SummonBlock.Invoke(g, minion, -1, s);
                }
            });

        private static ISimpleTask ReplaceDeckWithOpponent()
            => new CustomTask((g, c, s, t, st) =>
            {
                // The old deck leaves the game; an entity in no zone is lost by a clone (Rewind snapshot, Regression:, ).
                foreach (IPlayable p in c.DeckZone.GetAll().ToList()) c.SetasideZone.Add(c.DeckZone.Remove(p));
                foreach (IPlayable p in c.Opponent.DeckZone.GetAll())
                {
                    // Entity.FromCard(..., zone) inserts the copy into the
                    // requested zone; adding it again duplicates the deck.
                    Entity.FromCard(c, p.Card, zone: c.DeckZone);
                }
            });

        private static void AddForge(IDictionary<string, CardDef> cards)
        {
            cards["DEEP_027"] = new CardDef(new[] { "DEEP_027a", "DEEP_027b" }, new Power());
            cards["DEEP_027a"] = Effect(ComplexTask.DiscardRandomCard(2));
            cards["DEEP_027b"] = Effect(new ManaCrystalEmptyTask(-1));
            cards["DEEP_027t"] = Effect(new CustomTask((g, c, s, t, st) => { }));

            cards["TTN_430"] = Effect(new DiscoverTask(DiscoverType.DECK_MINION));
            cards["TTN_430t"] = Effect(new DiscoverTask(DiscoverType.DECK_MINION,
                new CopyTask(EntityType.TARGET, Zone.HAND, 1)));
            cards["TTN_458"] = Effect(RandomDamageMinions(5), null);
            cards["TTN_458t"] = Effect(ComplexTask.Create(
                new SetGameTagTask(GameTag.LIFESTEAL, 1, EntityType.SOURCE),
                RandomDamageMinions(5)));
            cards["TTN_490"] = Effect(DiscardSpellAndSummonImps(false));
            cards["TTN_490t"] = Effect(DiscardSpellAndSummonImps(true));

            cards["TTN_730"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new SummonCopyTask(EntityType.SOURCE)
                }
            });
            cards["TTN_730t"] = new CardDef(new Power
            {
                PowerTask = new MagneticTask(),
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new SummonCopyTask(EntityType.SOURCE)
                }
            });
            cards["TTN_730e2"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Attack_N(0), Effects.Health_N(0)) { UseScriptTag = true }
            });
            cards["TTN_801"] = new CardDef(new Power
            {
                Trigger = NatureSpellTrigger(false)
            });
            cards["TTN_801t"] = new CardDef(new Power
            {
                Trigger = NatureSpellTrigger(true)
            });
            cards["TTN_855t"] = Effect(ResurrectClassMinions(3));
            cards["TTN_855"] = Effect(ResurrectClassMinions(4));
            cards["TTN_951"] = Effect(ComplexTask.DrawFromDeck(1, SelfCondition.IsChooseOneCard));
            cards["TTN_951t"] = Effect(ComplexTask.Create(
                ComplexTask.DrawFromDeck(1, SelfCondition.IsChooseOneCard),
                new SetGameTagTask(GameTag.CHOOSE_BOTH, 1, EntityType.STACK)));
        }

        private static ISimpleTask DiscardSpellAndSummonImps(bool forged)
            => new CustomTask((g, c, s, t, st) =>
            {
                IPlayable[] spells = c.HandZone.Where(p => p.Card.Type == CardType.SPELL).ToArray();
                IPlayable spell = spells.Length == 0 ? null : spells[g.Random.Next(spells.Length)];
                if (spell == null) return;
                g.OnRandomHappened(spells.Length > 1);
                Generic.DiscardBlock.Invoke(c, spell);
                for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                {
                    Minion imp = Entity.FromCard(c, Cards.FromId("TTN_960t6")) as Minion;
                    if (imp == null) continue;
                    Generic.SummonBlock.Invoke(g, imp, -1, s);
                    if (forged)
                    {
                        Effects.Health_N(2).ApplyTo(imp);
                        imp.HasTaunt = true;
                    }
                }
            });

        private static ISimpleTask ResurrectClassMinions(int amount)
            => new CustomTask((g, c, s, t, st) =>
            {
                IPlayable[] pool = c.GraveyardZone.GetAll()
                    .Where(p => p.ToBeDestroyed && p.Card.Type == CardType.MINION &&
                                p.Card.Class == c.HeroClass)
                    .GroupBy(p => p.Card.Id).Select(group => group.First())
                    .OrderBy(_ => g.Random.Next()).Take(amount).ToArray();
                foreach (IPlayable dead in pool)
                {
                    if (c.BoardZone.IsFull) break;
                    if (Generic.Copy(c, s, dead, Zone.PLAY) is Minion minion)
                    {
                        minion.AttackDamage = 2;
                        minion.BaseHealth = 2;
                        minion.Damage = 0;
                    }
                }
            });

        private static Trigger NatureSpellTrigger(bool rush)
            => new Trigger(TriggerType.CAST_SPELL)
            {
                TriggerSource = TriggerSource.FRIENDLY,
                // CAST_SPELL conditions observe the event source, not the
                // triggered minion itself. Nature is school 4.
                Condition = new SelfCondition(p =>
                    p.Game.CurrentEventData?.EventSource is Spell spell &&
                    spell.Controller == p.Controller &&
                    spell.Card[GameTag.SPELL_SCHOOL] == 4),
                SingleTask = new SummonTask(rush ? "TTN_801t2" : "TTN_801t1")
            };

        private static void AddQuickdraw(IDictionary<string, CardDef> cards)
        {
            cards["WW_325"] = MultiKeywordCardsGen.Targeted(new Power
            {
                Aura = new AdaptiveCostEffect(p => 1, EffectOperator.SET,
                    SelfCondition.IsQuickdrawActive),
                PowerTask = new DamageTask(4, EntityType.TARGET, true)
            }, minion: true);
            cards["WW_384"] = Effect(new CustomTask((g, c, s, t, st) =>
            {
                bool quickdraw = SelfCondition.IsQuickdrawActive.Eval((IPlayable)s);
                DiscoverDeckSpellCopies(quickdraw).Process(g, c, s, t, st);
            }));
            cards["WW_403e"] = new CardDef(new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.AddCost(1))
                {
                    RemoveTrigger = (TriggerType.TURN_END, SelfCondition.IsMyTurn)
                },
                Trigger = new Trigger(TriggerType.PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = RemoveEnchantmentTask.Task,
                    RemoveAfterTriggered = true
                }
            });
            cards["WW_403"] = MultiKeywordCardsGen.Targeted(new Power
            {
                PowerTask = ComplexTask.Create(
                    new DamageTask(3, EntityType.TARGET, true),
                    MultiKeywordCardsGen.Quickdraw(AddOpponentNextCardCost()))
            }, optional: true);
            cards["WW_436"] = Effect(SummonTramCars());
            cards["WW_900"] = Effect(new CustomTask((g, c, s, t, st) =>
            {
                Minion[] enemies = c.Opponent.BoardZone.GetAll().ToArray();
                if (enemies.Length == 0) return;
                g.OnRandomHappened(true);
                Minion selected = enemies[g.Random.Next(enemies.Length)];
                Minion[] neighbors = selected.GetAdjacentMinions();
                selected.TakeDamage((IPlayable)s, 2);
                if (SelfCondition.IsQuickdrawActive.Eval((IPlayable)s))
                {
                    if (neighbors.Length > 0)
                    {
                        g.OnRandomHappened(true);
                        neighbors[g.Random.Next(neighbors.Length)].TakeDamage((IPlayable)s, 2);
                    }
                }
            }));
        }

        private static ISimpleTask AddOpponentNextCardCost()
            => new CustomTask((g, c, s, t, st) =>
            {
                if (!(s is IPlayable source)) return;

                // AddEnchantmentTask's OP_CONTROLLER target still creates the
                // enchantment with the caster as its controller.  Pocket Sand
                // attaches the aura to the opponent's controller, so create
                // the enchantment with that controller explicitly.
                Enchantment enchantment = Enchantment.GetInstance(
                    c.Opponent, source, c.Opponent, Cards.FromId("WW_403e"));
                enchantment.Card.Power?.Aura?.Activate(enchantment);
                enchantment.Card.Power?.Trigger?.Activate(enchantment);
            });

        private static ISimpleTask DiscoverDeckSpellCopies(bool opponent)
            => new CustomTask((g, c, s, t, st) =>
            {
                Controller owner = opponent ? c.Opponent : c;
                Card[] spells = owner.DeckZone.GetAll()
                    .Where(p => p.Card.Type == CardType.SPELL)
                    .OrderBy(_ => g.Random.Next()).Take(3)
                    .Select(p => p.Card).ToArray();
                if (spells.Length == 0) return;
                Generic.CreateChoiceCards.Invoke(c, s, null, ChoiceType.GENERAL,
                    ChoiceAction.HAND, spells, null);
            });

        private static ISimpleTask SummonTramCars()
            => new CustomTask((g, c, s, t, st) =>
            {
                if (!SelfCondition.IsQuickdrawActive.Eval((IPlayable)s))
                    DiscardLowestCostSpell().Process(g, c, s, t, st);
                for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                {
                    Minion tram = Entity.FromCard(c, Cards.FromId("WW_437t")) as Minion;
                    if (tram != null) Generic.SummonBlock.Invoke(g, tram, -1, s);
                }
            });

        private static ISimpleTask DiscardLowestCostSpell()
            => new CustomTask((g, c, s, t, st) =>
            {
                IPlayable[] spells = c.HandZone.Where(p => p.Card.Type == CardType.SPELL).ToArray();
                if (spells.Length == 0) return;
                int minimum = spells.Min(p => p.Cost);
                IPlayable[] candidates = spells.Where(p => p.Cost == minimum).ToArray();
                g.OnRandomHappened(candidates.Length > 1);
                Generic.DiscardBlock.Invoke(c, candidates[g.Random.Next(candidates.Length)]);
            });

        // Kept separate from the generated shared helper so targeted quickdraw
        // roots can retain their ordinary play requirements.
    }
}
