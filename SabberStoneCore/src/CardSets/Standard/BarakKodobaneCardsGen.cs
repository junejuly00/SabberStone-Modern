// SPDX-License-Identifier: AGPL-3.0-or-later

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
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using M63 = SabberStoneCore.CardSets.Standard.GoldwingMinionsCardsGen;
using M64 = SabberStoneCore.CardSets.Standard.EmeraldDreamMechanics;
using M74 = SabberStoneCore.CardSets.Standard.StrangeEnergyMinionsCardsGen;

namespace SabberStoneCore.CardSets.Standard
{
    internal static class BarakKodobaneCardsGen
    {
        private const GameTag NethrandamusRank = (GameTag)108001;
        private const GameTag PhoenixTarget = (GameTag)108002;
        private const GameTag PhoenixTurn = (GameTag)108003;

        private static readonly Dictionary<PlayReq, int> MinionTarget = new Dictionary<PlayReq, int>
        {
            { PlayReq.REQ_TARGET_TO_PLAY, 0 },
            { PlayReq.REQ_MINION_TARGET, 0 }
        };

        private static readonly Dictionary<PlayReq, int> OptionalMinionTarget = new Dictionary<PlayReq, int>
        {
            { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 },
            { PlayReq.REQ_MINION_TARGET, 0 }
        };

        private static readonly Dictionary<PlayReq, int> EnemyMinionTarget = new Dictionary<PlayReq, int>
        {
            { PlayReq.REQ_TARGET_TO_PLAY, 0 },
            { PlayReq.REQ_MINION_TARGET, 0 },
            { PlayReq.REQ_ENEMY_TARGET, 0 }
        };

        private static CardDef Effect(Action<Game, Controller, IEntity, IPlayable, TaskStack> action,
            Dictionary<PlayReq, int> requirements = null)
        {
            var task = new CustomTask((g, c, s, t, st) => action(g, c, s, t, st));
            return requirements == null
                ? new CardDef(new Power { PowerTask = task })
                : new CardDef(requirements, new Power { PowerTask = task });
        }

        private static Card RandomCard(Game game, Func<Card, bool> filter) => M63.RandomCard(game, filter);

        private static Minion[] Row(Controller controller) => M74.Row(controller);

        private static void Buff(Game game, IEntity source, IPlayable target, string enchantment, int num1 = -1)
        {
            if (target != null)
                Generic.AddEnchantmentBlock(game, Cards.FromId(enchantment), (IPlayable)source, target, num1);
        }

        private static Minion Summon(Game game, Controller controller, IEntity source, Card card)
        {
            if (card == null || controller.BoardZone.IsFull || card.Type != CardType.MINION)
                return null;

            var minion = Entity.FromCard(controller, card, new EntityData
            {
                { GameTag.ZONE, (int)Zone.PLAY },
                { GameTag.DISPLAYED_CREATOR, source.Id }
            }) as Minion;
            if (minion == null)
                return null;

            Generic.SummonBlock.Invoke(game, minion, -1, source);
            return minion.Zone?.Type == Zone.PLAY ? minion : null;
        }

        private static bool IsMinion(Card card) => card.Type == CardType.MINION;

        private static int LastPlayedCost(Controller controller)
        {
            PlayHistoryEntry last = controller.PlayHistory.LastOrDefault();
            return last.SourceCard?.Cost ?? 0;
        }

        private static void TransformRandomMinion(Game game, Controller controller, IEntity source, Minion minion)
        {
            if (minion == null || minion.Zone?.Type != Zone.PLAY)
                return;

            Card replacement = RandomCard(game, p => IsMinion(p) && p.Cost == minion.Card.Cost + 1);
            if (replacement != null)
                Generic.ChangeEntityBlock.Invoke(controller, minion, replacement, true);
        }

        private static readonly Race[] MinionTypes = Enum.GetValues(typeof(Race)).Cast<Race>()
            .Where(race => race != Race.INVALID && race != Race.ALL && race != Race.BLANK)
            .ToArray();

        private static IEnumerable<Race> TypesOf(Card card) => MinionTypes.Where(card.IsRace);

        internal static void BuffMenagerie(Game g, Controller c, IEntity source, string enchant)
        {
            List<Minion> candidates = Row(c).Where(m => m != source && TypesOf(m.Card).Any()).ToList();
            var usedTypes = new HashSet<Race>();
            for (int i = 0; i < 3 && candidates.Count > 0; i++)
            {
                List<Minion> eligible = candidates.Where(m =>
                    TypesOf(m.Card).Any(race => !usedTypes.Contains(race))).ToList();
                Minion chosen = M74.RandomOf(g, eligible);
                if (chosen == null)
                    break;
                usedTypes.Add(TypesOf(chosen.Card).First(race => !usedTypes.Contains(race)));
                candidates.Remove(chosen);
                Buff(g, source, chosen, enchant);
            }
        }


        internal static void AddAll(IDictionary<string, CardDef> cards)
        {
            cards["BAR_551"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    for (int cost = 1; cost <= 3; cost++)
                        M74.DrawWhere(g, c, p => p.Card.Type == CardType.SPELL && p.Card.Cost == cost);
                })
            });

            cards["BAR_721"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (c.DeckZone.IsFull)
                        return;
                    IPlayable wife = Entity.FromCard(c, Cards.FromId("BAR_721t"),
                        new EntityData { { GameTag.DISPLAYED_CREATOR, s.Id } });
                    Generic.ShuffleIntoDeck.Invoke(c, s, wife);
                })
            });
            cards["BAR_721t"] = new CardDef(new Power
            {
                TopdeckTask = new CustomTask((g, c, s, t, st) =>
                {
                    Minion wife = Summon(g, c, s, Cards.FromId("BAR_721t2"));
                    if (wife != null && wife.Zone?.Type == Zone.PLAY)
                        Generic.AttackBlock.Invoke(c, wife, c.Opponent.Hero, true, false);
                })
            });
            cards["BAR_721t2"] = new CardDef();

            cards["BAR_735"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    int amount = c.AmountHealedThisTurn;
                    if (amount <= 0)
                        return;
                    foreach (Minion enemy in Row(c.Opponent).ToArray())
                        Generic.DamageCharFunc.Invoke((IPlayable)s, enemy, amount, false);
                })
            });

            cards["BAR_876"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (c.SecretZone.Count > 0)
                        M74.DrawWhere(g, c, p => p.Card.Type == CardType.MINION);
                })
            });

            string[] fury = { "BAR_891", "BAR_891t", "BAR_891t2" };
            string[] furyEnchantments = { "BAR_891e", "BAR_891e2", "BAR_891e3" };
            for (int rank = 0; rank < fury.Length; rank++)
            {
                int ownRank = rank;
                cards[fury[rank]] = new CardDef(new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, st) =>
                    {
                        int currentRank = VolumeCardsGen.RankOf(c, ownRank);
                        Buff(g, s, c.Hero, furyEnchantments[currentRank]);
                    }),
                    Trigger = ownRank < fury.Length - 1 ? VolumeCardsGen.RankUp(fury) : null
                });
            }
            cards["BAR_891e"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Attack_N(2)) { IsOneTurnEffect = true }
            });
            cards["BAR_891e2"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Attack_N(3)) { IsOneTurnEffect = true }
            });
            cards["BAR_891e3"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Attack_N(4)) { IsOneTurnEffect = true }
            });

            cards["BAR_911"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    Minion[] victims = Row(c).Concat(Row(c.Opponent)).ToArray();
                    foreach (Minion victim in victims)
                        Generic.DamageCharFunc.Invoke((IPlayable)s, victim, 5, true);

                    int killed = victims.Count(victim => victim.ToBeDestroyed);
                    g.DeathProcessingAndAuraUpdate();
                    for (int i = 0; i < killed && c.DeckZone.Count > 0; i++)
                    {
                        IPlayable destroyed = c.DeckZone.Remove(g.Random.Next(c.DeckZone.Count));
                        if (destroyed != null)
                            c.GraveyardZone.Add(CeaselessCardsGen.RecordDestroyedCard(g, destroyed));
                    }
                })
            });

            cards["BT_102"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        foreach (Minion minion in Row(c).ToArray())
                            TransformRandomMinion(g, c, s, minion);
                    })
                }
            });

            cards["BT_106"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (!(s is Minion source))
                        return;
                    foreach (Minion adjacent in Row(c).Where(m => m != source &&
                        Math.Abs(m.ZonePosition - source.ZonePosition) == 1).ToArray())
                        TransformRandomMinion(g, c, source, adjacent);
                })
            });

            cards["BT_196"] = new CardDef(OptionalMinionTarget, new Power
            {
                TargetingCondition = new SelfCondition(p => p[Generic.DrawnOnTurn] != p.Game.Turn),
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (s[Generic.DrawnOnTurn] == g.Turn && s[Generic.DrawnOnTurn] > 0)
                    {
                        foreach (Minion minion in Row(c).Concat(Row(c.Opponent)).ToArray())
                            if (minion.Id != s.Id)
                                minion.Destroy();
                    }
                    else if (t is Minion target)
                        target.Destroy();
                })
            });

            cards["BT_230"] = new CardDef(EnemyMinionTarget, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (!(t is Minion target))
                        return;

                    var visited = new HashSet<int>();
                    Minion current = target;
                    while (current != null && visited.Add(current.Id))
                    {
                        int position = current.ZonePosition;
                        Minion[] neighbours = Row(c.Opponent)
                            .Where(m => m != current && !visited.Contains(m.Id) &&
                                Math.Abs(m.ZonePosition - position) == 1)
                            .ToArray();
                        Generic.DamageCharFunc.Invoke((IPlayable)s, current, 3, true);
                        bool killed = current.ToBeDestroyed;
                        g.DeathProcessingAndAuraUpdate();
                        if (!killed)
                            break;
                        current = M74.RandomOf(g,
                            neighbours.Where(m => m.Zone?.Type == Zone.PLAY && !m.ToBeDestroyed).ToList());
                    }
                })
            });

            cards["BT_254"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (g.CurrentEventData?.EventTarget is Minion)
                            M64.AddCopy(c, s, RandomCard(g, p => p.Type == CardType.SPELL &&
                                Cards.IsClassCard(p, CardClass.PRIEST)));
                    })
                }
            });

            cards["BT_302"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    bool hasEightCardsBeforeDraw = c.HandZone.Count >= 8;
                    IPlayable drawn = M74.DrawWhere(g, c, p => p.Card.Type == CardType.MINION);
                    if (drawn != null && hasEightCardsBeforeDraw)
                        Effects.ReduceCost(5).ApplyTo(drawn);
                })
            });

            cards["BT_481"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    int cost = s[NethrandamusRank];
                    for (int i = 0; i < 2; i++)
                        Summon(g, c, s, RandomCard(g, p => IsMinion(p) && p.Cost == cost));
                }),
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerActivation = TriggerActivation.HAND,
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) => s[NethrandamusRank]++)
                }
            });

            cards["BT_711"] = new CardDef(OptionalMinionTarget, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (c.SecretZone.Count == 0 || !(t is Minion target))
                        return;
                    if (Generic.ReturnToHandBlock.Invoke(target.Controller, target) && target.Zone is HandZone)
                        Buff(g, s, target, "BT_711e");
                })
            }) { TargetingAvailability = (c, card) => c.SecretZone.Count > 0 };
            cards["BT_711e"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.AddCost(2))
            });

            cards["BT_731"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.DEAL_DAMAGE)
                {
                    TriggerSource = TriggerSource.SELF,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventNumber > 0),
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (g.CurrentEventData?.EventTarget is Minion target &&
                            target.Controller == c.Opponent &&
                            target.Zone?.Type == Zone.PLAY && target != s)
                            Generic.ChangeEntityBlock.Invoke(target.Controller, target,
                                Cards.FromId("BT_731"), true);
                    })
                }
            });

            cards["BT_937"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = SelfCondition.IsOutcast,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        foreach (Minion enemy in Row(c.Opponent).ToArray())
                            Generic.DamageCharFunc.Invoke((IPlayable)s, enemy, 1, false);
                        Generic.DamageCharFunc.Invoke((IPlayable)s, c.Opponent.Hero, 1, false);
                    })
                }
            });

            cards["CATA_551"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                {
                    TriggerActivation = TriggerActivation.HAND,
                    TriggerSource = TriggerSource.FRIENDLY,
                    Condition = new SelfCondition(p => p.Card.IsRace(Race.DRAGON)),
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (s is IPlayable card && card.Zone is HandZone)
                            Generic.ChangeEntityBlock.Invoke(c, card, Cards.FromId("CATA_551t"), true);
                    })
                }
            });
            cards["CATA_551t"] = new CardDef();

            cards["CATA_616"] = new CardDef(new Power
            {
                Aura = new AdaptiveCostEffect(p => LastPlayedCost(p.Controller))
            });

            cards["CATA_EVENT_001"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                    HandAndPlayMechanics.ChooseInHand(c, s, c.HandZone.Where(p => p != s),
                        (g2, c2, s2, chosen) =>
                        {
                            Generic.AddEnchantmentBlock(g2, Cards.FromId("CATA_EVENT_001e"),
                                (IPlayable)s2, c2);
                            Enchantment marker = c2.AppliedEnchantments?.LastOrDefault(e =>
                                e.Card.Id == "CATA_EVENT_001e" && e[PhoenixTarget] == 0);
                            if (marker != null)
                            {
                                marker[PhoenixTarget] = chosen.Id;
                                marker[PhoenixTurn] = 3;
                            }
                        }))
            });
            cards["CATA_EVENT_001e"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (!(s is Enchantment marker) || marker[PhoenixTurn] <= 0)
                            return;
                        marker[PhoenixTurn]--;
                        if (marker[PhoenixTurn] > 0)
                            return;
                        IPlayable chosen = g.IdEntityDic.TryGetValue(marker[PhoenixTarget], out IPlayable entity)
                            ? entity
                            : null;
                        if (chosen != null && chosen.Controller == c && chosen.Zone is HandZone)
                        {
                            Generic.DiscardBlock.Invoke(c, chosen);
                            if (!c.BoardZone.IsFull && marker.Creator is IPlayable source &&
                                source.Controller == c && source.Zone?.Type == Zone.PLAY)
                                Generic.Copy(c, source, source, Zone.PLAY);
                            else
                                Summon(g, c, marker.Creator ?? marker, Cards.FromId("CATA_EVENT_001"));
                        }
                        marker.Remove();
                    })
                }
            });

            cards["CATA_EVENT_400"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    int spent = c.UseAllMana();
                    c.TotalManaSpentThisGame += spent;
                    Generic.NotifyManaSpent(c, (IPlayable)s, spent);
                    Summon(g, c, s, RandomCard(g, p => IsMinion(p) && p.Cost == spent));
                })
            });

            cards["CORE_ONY_018"] = new CardDef(new[] { "ONY_018t", "ONY_018t2" }, new Power());
            cards["ONY_018t"] = new CardDef(new Power
            {
                PowerTask = new HealTask(8, EntityType.HERO)
            });
            cards["ONY_018t2"] = new CardDef(new Power
            {
                PowerTask = new DamageTask(4, EntityType.OP_HERO, true)
            });

            cards["CORE_WON_141"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    BuffMenagerie(g, c, s, "WON_141e");
                })
            });
            cards["WON_141e"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(1))
            });

            cards["CS3_009"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    M64.AddCopy(c, s, RandomCard(g, p => p.Type == CardType.MINION &&
                        Cards.IsClassCard(p, CardClass.WARRIOR)));
                    M64.AddCopy(c, s, RandomCard(g, p => p.Type == CardType.SPELL &&
                        Cards.IsClassCard(p, CardClass.WARRIOR)));
                    M64.AddCopy(c, s, RandomCard(g, p => p.Type == CardType.WEAPON &&
                        Cards.IsClassCard(p, CardClass.WARRIOR)));
                })
            });

            cards["DED_003"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    IPlayable drawn = M74.DrawWhere(g, c,
                        p => p.Card.Type == CardType.SPELL && p.Card.ChooseOne);
                    if (drawn == null || drawn.ChooseOnePlayables == null)
                        return;
                    if (drawn.Zone is HandZone)
                        c.SetasideZone.Add(c.HandZone.Remove(drawn));
                    foreach (IPlayable option in drawn.ChooseOnePlayables)
                        if (option != null && c.HandZone.Count < c.HandZone.MaxSize)
                            M64.AddCopy(c, s, option.Card);
                })
            });

            cards["DED_005"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (c.Opponent.DeckZone.Count > 0)
                    {
                        if (c.Opponent.DeckZone.Count > 1)
                            g.OnRandomHappened(true);
                        IPlayable taken = c.Opponent.DeckZone.Remove(g.Random.Next(c.Opponent.DeckZone.Count));
                        if (taken != null)
                        {
                            taken.Controller = c;
                            if (c.HandZone.IsFull)
                                c.GraveyardZone.Add(taken);
                            else
                                c.HandZone.Add(taken);
                        }
                    }

                    if (!c.Opponent.DeckZone.IsFull)
                    {
                        IPlayable replacement = Entity.FromCard(c.Opponent, Cards.FromId("DED_005"),
                            new EntityData { { GameTag.DISPLAYED_CREATOR, s.Id } });
                        Generic.ShuffleIntoDeck.Invoke(c.Opponent, s, replacement);
                    }
                })
            });
        }
    }
}
