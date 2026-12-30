// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Standard
{
    internal static class AngstyRhapsodyCardsGen
    {
        private const GameTag LightshowCount = (GameTag)91086;
        internal const GameTag HealthChangedTurn = (GameTag)91087;

        private static readonly string[] Rhapsodies = { "JAM_018t", "JAM_018t2", "JAM_018t3", "JAM_018t4" };

        internal static void RhapsodyEnterHand(IPlayable card)
        {
            if (card.Card.Id == "JAM_018") RhapsodyChange(card);
        }

        internal static void RhapsodyChange(IPlayable card)
        {
            Game g = card.Controller.Game;
            g.OnRandomHappened(true);
            Generic.ChangeEntityBlock(card.Controller, card, Cards.FromId(Rhapsodies[g.Random.Next(Rhapsodies.Length)]), false);
        }

        internal static void RhapsodyTurnEnd(Controller c)
        {
            foreach (IPlayable card in c.HandZone.Where(p => Rhapsodies.Contains(p.Card.Id)).ToArray()) RhapsodyChange(card);
        }

        private const GameTag RommathUsed = (GameTag)91091;
        private const GameTag TrainingTurn = (GameTag)91088;
        internal const GameTag FireThisTurn = (GameTag)91089, FireTurns = (GameTag)91090;

        internal static void FireCast(Controller c, Card spell)
        {
            if (c.Game.CurrentPlayer == c && spell[GameTag.SPELL_SCHOOL] == 2) c[FireThisTurn] = 1;
        }

        internal static void FireTurnEnd(Controller c)
        {
            c[FireTurns] = ((c[FireTurns] << 1) | c[FireThisTurn]) & 7;
            c[FireThisTurn] = 0;
        }

        internal static void ClearTrainingMark(IPlayable card) => card.NativeTags.Remove(TrainingTurn);

        internal static void TrainingPlayed(Game g, Controller c, IPlayable card)
        {
            int turn = card[TrainingTurn];
            card[TrainingTurn] = 0;
            if (turn == g.Turn && turn != 0)
                TrainingDiscover(g, c, card);
        }

        private static void TrainingDiscover(Game g, Controller c, IEntity source)
        {
            Card[] choices = EmeraldDreamMechanics.DiscoverChoices(g, c,
                p => p.Type == CardType.MINION && p[GameTag.TAUNT] == 1);
            if (choices.Length == 0) return;
            Generic.CreateChoiceCards(c, source, null, ChoiceType.GENERAL, ChoiceAction.HAND, choices,
                new CustomTask((g2, c2, s2, t2, st2) =>
                {
                    if (t2?.Zone?.Type == Zone.HAND) t2[TrainingTurn] = g2.Turn;
                }));
        }

        private static ISimpleTask Disco(int cost, string enchant) => new CustomTask((g, c, s, t, st) =>
        {
            Card[] choices = EmeraldDreamMechanics.DiscoverChoices(g, c,
                p => p.Type == CardType.MINION && p.Cost == cost);
            if (choices.Length == 0) return;
            Generic.CreateChoiceCards(c, s, null, ChoiceType.GENERAL, ChoiceAction.SUMMON, choices, null);
            EmeraldDreamMechanics.LastChoice(c).BeforeSummonTask = new CustomTask((g2, c2, s2, t2, st2) =>
                StrangeEnergyMinionsCardsGen.Enchant(g2, s2, t2, enchant));
        });

        internal static void AddAll(IDictionary<string, CardDef> cards)
        {
            cards["DMF_521t"] = new CardDef();
            cards["DMF_521"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                    new WeaponTask("DMF_521t").Process(g, c, s, t, st))
            });
            cards["DMF_732"] = new CardDef(new Power
            {
                PowerTask = ComplexTask.Create(new ArmorTask(8), new CustomTask((g, c, s, t, st) =>
                {
                    Card card = GoldwingMinionsCardsGen.RandomCard(g,
                        x => x.Type == CardType.MINION && x.Cost == 8);
                    if (card != null)
                        new SummonTask(SummonSide.SPELL, card).Process(g, c, s, t, st);
                }))
            });
            cards["GDB_864"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    for (int i = 0; i < 2; i++)
                    {
                        Card card = GoldwingMinionsCardsGen.RandomCard(g,
                            x => x.Type == CardType.MINION && x.Cost == 1);
                        if (card != null)
                            new SummonTask(SummonSide.SPELL, card).Process(g, c, s, t, st);
                    }
                })
            });
            cards["REV_245"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    int draws = 1 + c.BoardZone.Count(m => m.Card[(GameTag)1965] > 0);
                    new DrawTask(draws).Process(g, c, s, t, st);
                })
            });
            cards["EDR_484"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerSource = TriggerSource.ALL_MINIONS_EXCEPT_SELF,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (t is Minion dead)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("EDR_484e"), (IPlayable)s, s, dead.AttackDamage);
                    })
                }
            });
            cards["EDR_484e"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Attack_N(0)) { UseScriptTag = true }
            });
            cards["ETC_420"] = new CardDef(StrangeEnergyMinionsCardsGen.FriendlyMinionIfAvailable, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (s is Minion tailor && t is Minion target)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_420e"), tailor, target,
                            tailor.AttackDamage, tailor.Health);
                })
            });
            cards["ETC_420e"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Attack_N(0), Effects.Health_N(0)) { UseScriptTag = true }
            });
            cards["END_035"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (c.DeckZone.Count != 0) return;
                    for (int i = 0; i < 5 && c.Opponent.DeckZone.Count > 0; i++)
                        DeckMechanics.Destroy(c.Opponent, c.Opponent.DeckZone.TopCard);
                })
            });
            cards["LEG_CS3_032"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    EitherTurn = true,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        int count = 7 - c.BoardZone.Count;
                        new SummonTask("ds1_whelptoken", count).Process(g, c, s, t, st);
                    })
                }
            });
            cards["ETC_305"] = new CardDef(new Dictionary<PlayReq, int>
            {
                { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
            }, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (!(t is Minion target)) return;
                    Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_305e"), (IPlayable)s, target);
                    if (target.AttackDamage == 0) target.Destroy();
                })
            });
            cards["ETC_305e"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Attack_N(-5), Effects.Health_N(-5))
            });
            cards["ETC_528"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    int beams = 2 + c[LightshowCount]++;
                    new EnqueueTask(beams, ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 2, true))
                        .Process(g, c, s, t, st);
                })
            });
            cards["EDR_227"] = new CardDef(new Power { DeathrattleTask = EmeraldDreamMechanics.ImbueTask() });
            cards["END_019"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (c.Hero.LastDamagedOnTurn == g.Turn)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("END_019e"), (IPlayable)s, s);
                })
            });
            cards["END_019e"] = new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(3)) });
            cards["ETC_070"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    int amount = c.Hero.Fatigue + 1;
                    Generic.DamageCharFunc(c.Hero, c.Hero, amount, false);
                    new SummonTask("ETC_070t", amount).Process(g, c, s, t, st);
                })
            });
            cards["ETC_070t"] = new CardDef();
            cards["ETC_373"] = new CardDef(new Power());
            cards["ETC_373a"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                    new SummonTask("ETC_373t", 5).Process(g, c, s, t, st))
            });
            cards["ETC_373b"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    foreach (Minion m in c.BoardZone.ToArray())
                        Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_373be"), (IPlayable)s, m);
                })
            });
            cards["ETC_373be"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Attack_N(2), Effects.Health_N(4), Effects.TauntEff)
            });
            cards["ETC_373t"] = new CardDef();
            cards["GDB_435"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    for (int i = 0; i < 3; i++)
                        Generic.ShuffleIntoDeck(c, s, Entity.FromCard(c, Cards.FromId("GDB_430")));
                })
            });
            cards["MAW_022"] = new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, st) =>
                {
                    var choices = c.Opponent.HandZone.ToList();
                    for (int i = 0; i < 2 && choices.Count > 0 && !c.HandZone.IsFull; i++)
                    {
                        g.OnRandomHappened(true);
                        int index = g.Random.Next(choices.Count);
                        Generic.Copy(c, s, choices[index], Zone.HAND);
                        choices.RemoveAt(index);
                    }
                })
            });
            cards["MEND_305"] = new CardDef(new Dictionary<PlayReq, int>
            {
                { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 },
                { PlayReq.REQ_FRIENDLY_TARGET, 0 }, { PlayReq.REQ_TARGET_WITH_RACE, (int)Race.BEAST }
            }, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    StrangeEnergyMinionsCardsGen.Enchant(g, s, t, "MEND_305e");
                    var beasts = c.HandZone.Where(p => p.Card.Type == CardType.MINION && p.Card.IsRace(Race.BEAST)).ToList();
                    var picked = StrangeEnergyMinionsCardsGen.RandomOf(g, beasts);
                    StrangeEnergyMinionsCardsGen.Enchant(g, s, picked, "MEND_305e");
                })
            });
            cards["MEND_305e"] = new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(2)) });
            cards["MIS_711"] = new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, st) =>
                {
                    for (int i = 0; i < 3; i++)
                        Generic.ShuffleIntoDeck(c.Opponent, s, Entity.FromCard(c.Opponent, Cards.FromId("BOT_511t")));
                })
            });
            cards["ONY_026"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    bool holy = c.HandZone.Any(p => p.Card.Type == CardType.SPELL && p.Card[GameTag.SPELL_SCHOOL] == 5);
                    bool shadow = c.HandZone.Any(p => p.Card.Type == CardType.SPELL && p.Card[GameTag.SPELL_SCHOOL] == 6);
                    if (holy && shadow)
                        new DamageTask(3, EntityType.ALLMINIONS_NOSOURCE).Process(g, c, s, t, st);
                })
            });
            cards["REV_840"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    var targets = c.BoardZone.Concat(c.Opponent.BoardZone)
                        .Where(m => !(m is Location) && !m.IsDead).ToArray();
                    new DamageTask(2, EntityType.ALLMINIONS, true).Process(g, c, s, t, st);
                    int killed = targets.Count(m => m.IsDead && m[FacelessReplicatorCardsGen.KillingSource] == s.Id);
                    g.DeathProcessingAndAuraUpdate();
                    if (killed > 0)
                        new SummonTask("REV_845", killed).Process(g, c, s, t, st);
                })
            });
            cards["REV_239"] = DiscardCardsGen.OnPlayOrDiscard(
                () => ComplexTask.DestroyRandomTargets(1, EntityType.OP_MINIONS));
            cards["REV_319"] = new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, st) =>
                {
                    IPlayable drawn = StrangeEnergyMinionsCardsGen.DrawWhere(g, c, p => p.Card.Type == CardType.MINION);
                    if (drawn != null && drawn.Zone == c.HandZone)
                        StrangeEnergyMinionsCardsGen.Enchant(g, s, drawn, "REV_319e");
                })
            });
            cards["REV_319e"] = new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(8)) });
            cards["RLK_539"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END) { SingleTask = new DamageTask(6, EntityType.OP_HERO) }
            });
            cards["SCH_138"] = new CardDef(new Dictionary<PlayReq, int>
            {
                { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
            }, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    StrangeEnergyMinionsCardsGen.Enchant(g, s, t, "SCH_138e");
                    StrangeEnergyMinionsCardsGen.Enchant(g, s, t, "SCH_138e2");
                })
            });
            cards["SCH_138e"] = new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(8)) });
            cards["SCH_138e2"] = new CardDef(new Power
            {
                Enchant = new Enchant(new Effect(GameTag.CANNOT_ATTACK_HEROES, EffectOperator.SET, 1)),
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    SingleTask = new SetGameTagTask(GameTag.CANNOT_ATTACK_HEROES, 0, EntityType.TARGET),
                    RemoveAfterTriggered = true
                }
            });
            cards["SCH_533"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (c.BoardZone.IsFull) return;
                    var pick = StrangeEnergyMinionsCardsGen.RandomOf(g,
                        c.DeckZone.Where(p => p.Card.Type == CardType.MINION).ToList());
                    if (!(pick is Minion)) return;
                    Minion summoned = (Minion)c.DeckZone.Remove(pick);
                    Generic.SummonBlock.Invoke(g, summoned, -1, s);
                    StrangeEnergyMinionsCardsGen.Enchant(g, s, summoned, "SCH_533e");
                })
            });
            cards["SCH_533e"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.TauntEff, new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1))
            });
            cards["SCH_616"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new DrawTask(2)
                }
            });
            cards["SW_043"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    IPlayable drawn = StrangeEnergyMinionsCardsGen.DrawWhere(g, c,
                        p => p.Card.Type == CardType.SPELL && p.Card[GameTag.SPELL_SCHOOL] == 7);
                    if (drawn != null && drawn.Zone == c.HandZone)
                        StrangeEnergyMinionsCardsGen.Enchant(g, s, drawn, "SW_043e");
                })
            });
            cards["SW_043e"] = new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(2)) });
            cards["RLK_831"] = new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, st) =>
                {
                    IPlayable pick = StrangeEnergyMinionsCardsGen.RandomOf(g,
                        c.Opponent.HandZone.Where(p => p.Card.Type == CardType.MINION).ToList());
                    if (pick != null)
                        Generic.ChangeEntityBlock(c.Opponent, pick, Cards.FromId("RLK_831"), true);
                })
            });
            cards["SW_034"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    for (int i = 0; i < 4 && !c.BoardZone.IsFull; i++)
                    {
                        Card card = GoldwingMinionsCardsGen.RandomCard(g,
                            x => x.Type == CardType.MINION && x.Cost == 5);
                        if (card == null) break;
                        var minion = (Minion)Entity.FromCard(c, card);
                        Generic.AddEnchantmentBlock(g, Cards.FromId("SW_034e"), (IPlayable)s, minion);
                        Generic.SummonBlock(g, minion, -1, s);
                    }
                })
            });
            cards["SW_034e"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.SetAttack(2), Effects.SetMaxHealth(2))
            });
            cards["TIME_614"] = new CardDef(new Dictionary<PlayReq, int>
            {
                { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 },
                { PlayReq.REQ_ENEMY_TARGET, 0 }
            }, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (c[HealthChangedTurn] == g.Turn && t != null)
                        new DamageTask(6, EntityType.TARGET).Process(g, c, s, t, st);
                })
            }) { TargetingAvailability = (c, card) => c[HealthChangedTurn] == c.Game.Turn };
            cards["ETC_339"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.OVERHEAL)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        int amount = g.CurrentEventData.EventNumber;
                        Card pick = GoldwingMinionsCardsGen.RandomCard(g,
                            p => p.Type == CardType.MINION && p.Cost == amount);
                        if (pick != null) new SummonTask(SummonSide.DEFAULT, pick).Process(g, c, s, t, st);
                    })
                }
            });
            cards["GDB_123"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (!c.HandZone.IsFull)
                    {
                        var echo = Entity.FromCard(c, s.Card, new EntityData { { GameTag.GHOSTLY, 1 } }, c.HandZone);
                        echo[GameTag.DISPLAYED_CREATOR] = s.Id;
                        g.GhostlyCards.Add(echo.Id);
                    }
                    Card card = GoldwingMinionsCardsGen.RandomCard(g,
                        p => p.Type == CardType.MINION && p.IsRace(Race.DEMON));
                    if (card == null || c.HandZone.IsFull) return;
                    IPlayable demon = Entity.FromCard(c, card);
                    if (Generic.AddHandPhase(c, demon))
                        Effects.ReduceCost(2).ApplyTo(demon);
                })
            });
            cards["JAIL_909"] = new CardDef(new Power
            {
                ComboTask = new CustomTask((g, c, s, t, st) =>
                    Generic.AddEnchantmentBlock(g, Cards.FromId("JAIL_909e"), (IPlayable)s, s,
                        c.NumCardsPlayedThisTurn - 1))
            });
            cards["JAIL_909e"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Attack_N(0), Effects.Health_N(0)) { UseScriptTag = true }
            });
            cards["MIS_710"] = new CardDef(new Power
            {
                Aura = new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD, p => p.Controller.Hero.AttackDamage)
            });
            cards["ONY_006"] = new CardDef(new Dictionary<PlayReq, int>
            {
                { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
            }, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    int amount = 1 + c.HandZone.Count(p => p.Card.Type == CardType.SPELL);
                    ComplexTask.Create(new IncludeAdjacentTask(EntityType.TARGET, true),
                        new DamageTask(amount, EntityType.STACK, true)).Process(g, c, s, t, st);
                })
            });
            cards["SW_114"] = new CardDef(new Dictionary<PlayReq, int>
            {
                { PlayReq.REQ_TARGET_TO_PLAY, 0 }
            }, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    int amount = c.OverloadLocked + c.OverloadOwed;
                    c.OverloadLocked = 0;
                    c.OverloadOwed = 0;
                    new DamageTask(amount, EntityType.TARGET, true).Process(g, c, s, t, st);
                })
            });
            cards["JAIL_EVENT_102"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    for (int i = 0; i < 2; i++)
                    {
                        foreach (Controller owner in new[] { c, c.Opponent })
                        {
                            if (owner.BoardZone.IsFull) continue;
                            Card pick = GoldwingMinionsCardsGen.RandomCard(g,
                                p => p.Type == CardType.MINION && p.Cost == 2);
                            if (pick != null)
                                new SummonTask(SummonSide.SPELL, pick).Process(g, owner, s, t, st);
                        }
                    }
                    foreach (Minion minion in c.BoardZone.Where(m => !(m is Location)).ToArray())
                    {
                        Card pick = GoldwingMinionsCardsGen.RandomCard(g,
                            p => p.Type == CardType.MINION && p.Cost == minion.Card.Cost + 1);
                        if (pick != null) Generic.TransformBlock(c, pick, minion);
                    }
                })
            });
            cards["EDR_780"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (c.BoardZone.IsFull) return;
                    var copy = Generic.Copy(c, s, (IPlayable)s, Zone.PLAY) as Minion;
                    if (copy == null || copy.Zone != c.BoardZone) return;
                    g.OnRandomHappened(true);
                    IPlayable illusion = g.Random.Next(2) == 0 ? (IPlayable)s : copy;
                    Generic.AddEnchantmentBlock(g, Cards.FromId("EDR_780e1"), (IPlayable)s, illusion);
                })
            });
            cards["EDR_780e1"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.ENCHANTMENT_TARGET,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (g.CurrentEventData?.EventNumber > 0 && s is Enchantment e && e.Target is Minion minion)
                            minion.Destroy();
                    })
                }
            });
            cards["MEND_044"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (!(t is Minion minion)) return;
                    Generic.AddEnchantmentBlock(g, Cards.FromId("MEND_044e4"), (IPlayable)s, minion);
                    DormantMechanics.PutToSleep(minion, 1);
                    // Wake-up is at end of turn, not at the usual dormant turn-start boundary.
                    minion[GameTag.CUSTOMTEXT1] = 0;
                    Generic.AddEnchantmentBlock(g, Cards.FromId("MEND_044e3"), (IPlayable)s, c, g.Turn, minion.Id);
                })
            });
            cards["MEND_044e4"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Health_N(2), Effects.TauntEff)
            });
            cards["MEND_044e3"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    EitherTurn = true,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (g.CurrentPlayer != c || g.Turn <= s[GameTag.TAG_SCRIPT_DATA_NUM_1]) return;
                        if (g.IdEntityDic.TryGetValue(s[GameTag.TAG_SCRIPT_DATA_NUM_2], out IPlayable target) &&
                            target is Minion minion && minion.Zone == minion.Controller.BoardZone)
                            DormantMechanics.Awaken(minion);
                        ((Enchantment)s).Remove();
                    })
                }
            });
            cards["TIME_443"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    bool attack = !c.DeckZone.Any(p => p.Card.Type == CardType.MINION);
                    var summoned = new List<Minion>();
                    foreach (string id in new[] { "TIME_443t2", "TIME_443t" })
                    {
                        if (c.BoardZone.IsFull) break;
                        var hound = (Minion)Entity.FromCard(c, Cards.FromId(id));
                        Generic.SummonBlock(g, hound, -1, s);
                        if (hound.Zone == c.BoardZone) summoned.Add(hound);
                    }
                    if (!attack) return;
                    foreach (Minion hound in summoned)
                    {
                        if (hound.Zone != c.BoardZone || hound.IsDead) continue;
                        var enemies = c.Opponent.BoardZone.Where(m => !m.Untouchable && !m.IsDead)
                            .Cast<ICharacter>().ToList();
                        if (!c.Opponent.Hero.IsDead) enemies.Add(c.Opponent.Hero);
                        if (enemies.Count == 0) break;
                        int health = enemies.Min(e => e.Health);
                        var targets = enemies.Where(e => e.Health == health).ToList();
                        ICharacter target = StrangeEnergyMinionsCardsGen.RandomOf(g, targets);
                        EventMetaData outer = g.CurrentEventData;
                        Generic.AttackBlock(c, hound, target, true, false);
                        c.NumOptionsPlayedThisTurn--;
                        g.CurrentEventData = outer;
                    }
                })
            });
            cards["TIME_443t"] = new CardDef();
            cards["TIME_443t2"] = new CardDef();
            cards["ETC_506"] = new CardDef(new Power { PowerTask = Disco(5, "ETC_506e") });
            cards["ETC_506t"] = new CardDef(new Power { PowerTask = Disco(1, "ETC_506te") });
            cards["ETC_506e"] = new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(1)) });
            cards["ETC_506te"] = new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(5)) });
            cards["GDB_227"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    Card[] choices = EmeraldDreamMechanics.DiscoverChoices(g, c, p => p.Type == CardType.SPELL);
                    if (choices.Length == 0) return;
                    Generic.CreateChoiceCards(c, s, null, ChoiceType.GENERAL, ChoiceAction.HAND, choices,
                        new CustomTask((g2, c2, s2, t2, st2) =>
                        {
                            if (c2.Hero.Armor < 2) return;
                            c2.Hero.Armor -= 2;
                            Card[] second = EmeraldDreamMechanics.DiscoverChoices(g2, c2, p => p.Type == CardType.SPELL);
                            if (second.Length > 0)
                                Generic.CreateChoiceCards(c2, s2, null, ChoiceType.GENERAL, ChoiceAction.HAND, second, null);
                        }));
                })
            });
            cards["JAM_018"] = new CardDef(new Power { PowerTask = new DamageTask(3, EntityType.ALLMINIONS, true) });
            foreach (string id in Rhapsodies)
                cards[id] = new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    new DamageTask(3, EntityType.ALLMINIONS, true).Process(g, c, s, t, st);
                    g.DeathProcessingAndAuraUpdate();
                    switch (s.Card.Id)
                    {
                        case "JAM_018t": new DrawTask(3).Process(g, c, s, t, st); break;
                        case "JAM_018t2": new DamageTask(3, EntityType.ALLMINIONS, true).Process(g, c, s, t, st); break;
                        case "JAM_018t3": StrangeEnergyMinionsCardsGen.Enchant(g, s, c.Hero, "JAM_018t3e"); break;
                        case "JAM_018t4": if (!c.BoardZone.IsFull) Generic.SummonBlock(g, (Minion)Entity.FromCard(c, Cards.FromId("JAM_018t5")), -1, s); break;
                    }
                }) });
            cards["JAM_018t3e"] = new CardDef(new Power { Enchant = new Enchant(Effects.Attack_N(5)) { IsOneTurnEffect = true } });
            cards["JAM_018t5"] = new CardDef();
            cards["RLK_803"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (c[RommathUsed] != 0) return;
                    c[RommathUsed] = 1;
                    foreach (Card spell in c.SpellsCastOutsideStartingDeck.ToArray())
                        CardEventCounters.Recast(g, c, s, spell, false);
                })
            });
            cards["SW_113"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (c[FireTurns] != 7) return;
                    for (int i = 0; i < 3; i++)
                    {
                        var enemies = c.Opponent.BoardZone.Where(m => !m.IsDead && !m.Untouchable)
                            .Cast<ICharacter>().ToList();
                        if (!c.Opponent.Hero.IsDead) enemies.Add(c.Opponent.Hero);
                        if (enemies.Count == 0) break;
                        ICharacter target = StrangeEnergyMinionsCardsGen.RandomOf(g, enemies);
                        var fireball = (Spell)Entity.FromCard(c, Cards.FromId("CS2_029"));
                        Generic.CastSpell(c, g, fireball, target, 0);
                        g.DeathProcessingAndAuraUpdate();
                    }
                })
            });
            cards["MAW_011"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    var dead = c.DeathrattleMinionsDied.GroupBy(card => card.Id)
                        .Select(group => group.First()).ToList();
                    var choices = new List<Card>();
                    while (choices.Count < 3 && dead.Count > 0)
                    {
                        int index = g.Random.Next(dead.Count);
                        choices.Add(dead[index]);
                        dead.RemoveAt(index);
                    }
                    if (choices.Count == 0) return;
                    g.OnRandomHappened(true);
                    Generic.CreateChoiceCards(c, s, null, ChoiceType.GENERAL, ChoiceAction.HAND, choices.ToArray(),
                        new CustomTask((g2, c2, s2, t2, st2) =>
                        {
                            if (!(s2 is Minion owner) || t2 == null) return;
                            Enchantment e = Enchantment.GetInstance(c2, owner, owner, Cards.FromId("MAW_011e"));
                            e.CapturedCard = t2.Card;
                            ActivateCapturedDeathrattleTask.Task.Process(g2, c2, owner, e);
                        }));
                })
            });
            cards["MAW_011e"] = new CardDef(new Power { DeathrattleTask = ActivateCapturedDeathrattleTask.Task });
            cards["RLK_913"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    Condition = SelfCondition.IsDefenderDead,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (!(g.CurrentEventData?.EventTarget is Minion victim)) return;
                        Card dead = victim.Card;
                        g.DeathProcessingAndAuraUpdate();
                        if (!c.BoardZone.IsFull)
                            Generic.SummonBlock(g, (Minion)Entity.FromCard(c, dead), -1, s);
                    })
                }
            });
            cards["NX2_029"] = new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, st) => TrainingDiscover(g, c, s)) });
            cards["REV_006"] = TomeTranslatorCardsGen.Suspicious(p => p.Type == CardType.WEAPON);
        }
    }
}
