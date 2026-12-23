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
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using L = SabberStoneCore.CardSets.Standard.LocationMechanics;
using M63 = SabberStoneCore.CardSets.Standard.GoldwingMinionsCardsGen;
using M64 = SabberStoneCore.CardSets.Standard.EmeraldDreamMechanics;
using M68 = SabberStoneCore.CardSets.Standard.DeckMechanics;
using M74 = SabberStoneCore.CardSets.Standard.StrangeEnergyMinionsCardsGen;
using M85 = SabberStoneCore.CardSets.Standard.BreakingOutMechanics;

namespace SabberStoneCore.CardSets.Standard
{
    internal static class RevCardsGen
    {
        private const GameTag ImpMarker = (GameTag)1965;
        private const GameTag SlimeCard = (GameTag)90150;
        private const GameTag CourierCopy = (GameTag)123003;

        private static readonly Dictionary<PlayReq, int> EnemyMinionTarget = new Dictionary<PlayReq, int>
        {
            { PlayReq.REQ_TARGET_TO_PLAY, 0 },
            { PlayReq.REQ_MINION_TARGET, 0 },
            { PlayReq.REQ_ENEMY_TARGET, 0 }
        };

        private static readonly Dictionary<PlayReq, int> FriendlyMinionTarget = new Dictionary<PlayReq, int>
        {
            { PlayReq.REQ_TARGET_TO_PLAY, 0 },
            { PlayReq.REQ_MINION_TARGET, 0 },
            { PlayReq.REQ_FRIENDLY_TARGET, 0 }
        };

        private static readonly Dictionary<PlayReq, int> FriendlyUndeadTarget = new Dictionary<PlayReq, int>
        {
            { PlayReq.REQ_TARGET_TO_PLAY, 0 },
            { PlayReq.REQ_MINION_TARGET, 0 },
            { PlayReq.REQ_FRIENDLY_TARGET, 0 },
            { PlayReq.REQ_TARGET_WITH_RACE, (int)Race.UNDEAD }
        };

        private static Minion[] FriendlyMinions(Controller c) =>
            c.BoardZone.GetAll().Where(m => !(m is Location) && m.Card.Type == CardType.MINION).ToArray();

        private static Minion Summon(Game g, Controller c, IEntity source, string id, int attack = -1, int health = -1)
        {
            if (c.BoardZone.IsFull)
                return null;

            Card card = Cards.FromId(id);
            Minion minion = card == null ? null : Entity.FromCard(c, card) as Minion;
            if (minion == null)
                return null;
            if (attack >= 0)
            {
                minion.AttackDamage = attack;
                minion.BaseHealth = health;
                minion.Damage = 0;
            }
            Generic.SummonBlock.Invoke(g, minion, -1, source);
            return minion.Zone == c.BoardZone ? minion : null;
        }

        private static void CastSpell(Game g, Controller c, IEntity source, Card card)
        {
            if (card == null || card.Type != CardType.SPELL)
                return;

            Spell spell = Entity.FromCard(c, card) as Spell;
            if (spell == null)
                return;

            ICharacter target = spell.Card.RequiresTarget ? spell.GetRandomValidTarget() : null;
            if (spell.Card.MustHaveTargetToPlay && target == null)
            {
                c.GraveyardZone.Add(spell);
                return;
            }

            Generic.CastSpell(c, g, spell, target, spell.Card.ChooseOne ? g.Random.Next(1, 3) : 0);
        }

        private static Card LastShadowSpell(Controller c)
        {
            for (int i = c.PlayHistory.Count - 1; i >= 0; i--)
            {
                PlayHistoryEntry entry = c.PlayHistory[i];
                if (entry.SourceCard != null && entry.SourceCard.Type == CardType.SPELL &&
                    entry.SourceCard[GameTag.SPELL_SCHOOL] == 6)
                    return entry.SourceCard;
            }
            return null;
        }

        private static void ExplodeSkeleton(Game g, Controller c, IEntity source)
        {
            List<ICharacter> enemies = M85.Enemies(c);
            if (enemies.Count == 0)
                return;
            g.OnRandomHappened(enemies.Count > 1);
            Generic.DamageCharFunc.Invoke((IPlayable)source, enemies[g.Random.Next(enemies.Count)], 2, false);
        }

        private static bool UndeadDiedAfterLastTurn(Controller c) =>
            c[CombatCardsGen.LastUndeadDeathTurn] >
            c[CombatCardsGen.LastCompletedUndeadOwnerTurn];

        private static Card RandomMinionTwoCostsHigher(Game g, int cost) =>
            M63.RandomCard(g, card => card.Type == CardType.MINION && card.Cost == cost + 2);

        private static void TransformForDisguise(Game g, Controller c, IEntity source, Minion oldMinion)
        {
            if (oldMinion == null || oldMinion.Zone != c.BoardZone || oldMinion is Location)
                return;

            Card replacement = RandomMinionTwoCostsHigher(g, oldMinion.Card.Cost);
            if (replacement == null)
                return;
            Generic.ChangeEntityBlock(c, oldMinion, replacement, true);
        }

        private static void AddClassDeckCopy(Game g, Controller c, IEntity source, Func<IPlayable, bool> filter)
        {
            List<IPlayable> choices = M68.DiscoverOptions(g, c, filter);
            M68.ShowDeckCards(g, c, source, choices,
                (g2, c2, s2, picked, copy, others) =>
                {
                    if (picked != null)
                        M64.AddCopy(c2, s2, picked.Card);
                });
        }

        private static void DiscoverClassAndDrawCopies(Game g, Controller c, IEntity source)
        {
            List<IPlayable> choices = M68.DiscoverOptions(g, c, p => Cards.IsClassCard(p.Card, c.HeroClass));
            M68.ShowDeckCards(g, c, source, choices,
                (g2, c2, s2, picked, copy, others) =>
                {
                    if (picked == null)
                        return;
                    foreach (IPlayable card in c2.DeckZone.Where(p => p.Card.Id == picked.Card.Id).ToArray())
                        if (card.Zone == c2.DeckZone) // an earlier Casts When Drawn copy may have drawn it
                            Generic.Draw(c2, card);
                });
        }

        internal static void AddAll(IDictionary<string, CardDef> cards)
        {
            // REV_370 Party Crasher: throw a random minion from hand at an enemy minion.
            cards["REV_370"] = new CardDef(new Dictionary<PlayReq, int>
            {
                { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 },
                { PlayReq.REQ_MINION_TARGET, 0 },
                { PlayReq.REQ_ENEMY_TARGET, 0 }
            }, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (!(t is Minion target))
                        return;
                    IPlayable thrown = M74.RandomOf(g, c.HandZone.Where(p => p.Card.Type == CardType.MINION).ToList());
                    if (thrown == null)
                        return;
                    if (!(thrown is Minion minion))
                        return;
                    c.HandZone.Remove(minion);
                    Generic.SummonBlock.Invoke(g, minion, -1, s);
                    if (minion.Zone == c.BoardZone && !minion.ToBeDestroyed && !target.ToBeDestroyed)
                        new AttackTask(EntityType.SOURCE, EntityType.TARGET).Process(g, c, minion, target, st);
                })
            });

            // REV_371 Vile Library.
            L.Targets("REV_371", L.IsFriendlyMinion);
            cards["REV_371"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (!(t is Minion target))
                        return;
                    int repeats = 1 + FriendlyMinions(c).Count(m => m[ImpMarker] > 0);
                    for (int i = 0; i < repeats; i++)
                        M74.Enchant(g, s, target, "REV_371e");
                })
            });
            cards["REV_371e"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(1))
            });

            // REV_373 Lady Darkvein and the spell held by each Shade.
            cards["REV_373"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    Card shadow = LastShadowSpell(c);
                    for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                    {
                        Minion shade = Summon(g, c, s, "REV_373t");
                        if (shade == null)
                            continue;
                        if (shadow != null)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("REV_373e"), (IPlayable)s, shade, shadow.AssetId);
                    }
                })
            });
            cards["REV_373e"] = new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (!(t is Enchantment enchantment) || enchantment.ScriptTag1 <= 0)
                        return;
                    CastSpell(g, c, s, g.ResolveCard(enchantment.ScriptTag1));
                })
            });
            cards["REV_373t"] = new CardDef();

            // REV_377 Invitation Courier: copy a card added to hand from another class while this is in play.
            cards["REV_377"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.ZONE)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (!(s is Minion courier) || !(t is IPlayable added) || added.Zone != c.HandZone ||
                            courier.Zone != c.BoardZone || added[CourierCopy] != 0 || c.HandZone.IsFull ||
                            Cards.IsClassOrNeutral(added.Card, c.HeroClass))
                            return;
                        IPlayable copy = Entity.FromCard(c, added.Card, new EntityData
                        {
                            { GameTag.DISPLAYED_CREATOR, courier.Id },
                            { CourierCopy, 1 }
                        });
                        Generic.AddHandPhase.Invoke(c, copy);
                    })
                }
            });

            // REV_506 Sinful Brand.
            cards["REV_506"] = new CardDef(EnemyMinionTarget, new Power
            {
                PowerTask = new AddEnchantmentTask("REV_506e", EntityType.TARGET)
            });
            cards["REV_506e"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.ENCHANTMENT_TARGET,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (s is Enchantment enchantment && enchantment.Target is Minion target)
                            target.Controller.Hero.TakeDamage((IPlayable)s, 1);
                    })
                }
            });
            cards["REV_506e2"] = new CardDef(new Power());

            // REV_514 Kel'Thuzad resurrects Volatile Skeletons; overflow follows REV_845's deathrattle.
            cards["REV_514"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    IPlayable[] skeletons = c.GraveyardZone
                        .Where(p => p.Card.Id == "REV_845")
                        .ToArray();
                    foreach (IPlayable skeleton in skeletons)
                    {
                        if (c.BoardZone.IsFull)
                            ExplodeSkeleton(g, c, s);
                        else
                        {
                            Generic.Copy(c, s, skeleton, Zone.PLAY);
                        }
                    }
                })
            });

            // REV_750 Sinstone Graveyard.
            L.Untargeted("REV_750");
            cards["REV_750"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    int otherCards = c.PlayHistory.Count(entry => entry.SourceController == c.PlayerId &&
                        entry.Turn == g.Turn && entry.SourceId != s.Id);
                    Summon(g, c, s, "REV_750t2", 1 + otherCards, 1 + otherCards);
                })
            });
            cards["REV_750t2"] = new CardDef();

            // REV_826 Private Eye casts one Secret, or two when Combo is active.
            cards["REV_826"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) => CastSecrets(g, c, s, 1)),
                ComboTask = new CustomTask((g, c, s, t, st) => CastSecrets(g, c, s, 2))
            });

            // REV_901 Dispossessed Soul discovers a copy from the deck when a Location is controlled.
            cards["REV_901"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (c.BoardZone.All(m => !(m is Location)))
                        return;
                    AddClassDeckCopy(g, c, s, p => true);
                })
            });

            // REV_916 Creepy Painting copies the next other minion death.
            cards["REV_916"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerSource = TriggerSource.ALL_MINIONS_EXCEPT_SELF,
                    Condition = new SelfCondition(p => p is Minion dead && !(dead is Location)),
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (!(s is Minion painting) || !(t is Minion dead) || dead is Location ||
                            painting.Zone != c.BoardZone)
                            return;
                        Generic.ChangeEntityBlock(c, painting, dead.Card, true);
                    })
                }
            });

            // REV_920 Convincing Disguise and its Infused form.
            Power disguise = new Power
            {
                Trigger = MultiKeywordCardsGen.Infuse(4, "REV_920t"),
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (s is IPlayable playable && playable.Card.Id == "REV_920t")
                    {
                        foreach (Minion minion in FriendlyMinions(c).ToArray())
                            TransformForDisguise(g, c, s, minion);
                    }
                    else if (t is Minion target)
                        TransformForDisguise(g, c, s, target);
                })
            };
            cards["REV_920"] = new CardDef(FriendlyMinionTarget, disguise);
            cards["REV_920t"] = new CardDef(new Power { PowerTask = disguise.PowerTask });
            cards["REV_925"] = new CardDef();

            // REV_948 Service Bell discovers a class card from the deck and draws every copy.
            cards["REV_948"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    DiscoverClassAndDrawCopies(g, c, s);
                })
            });

            // REV_959 Ghastly Gravedigger.
            cards["REV_959"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (!c.SecretZone.Any() || c.Opponent.HandZone.Count == 0)
                        return;
                    IPlayable[] hand = c.Opponent.HandZone.ToArray();
                    Generic.CreateChoiceCards.Invoke(c, s, hand, ChoiceType.GENERAL, ChoiceAction.STACK,
                        hand.Select(p => p.Card).ToArray(), new CustomTask((gg, cc, ss, picked, stack) =>
                        {
                            int index = cc.Choice?.Choices.IndexOf(picked?.Id ?? 0) ?? -1;
                            IPlayable original = index >= 0 && stack?.Playables != null && index < stack.Playables.Count
                                ? stack.Playables[index]
                                : null;
                            if (original?.Zone == cc.Opponent.HandZone && !cc.Opponent.DeckZone.IsFull)
                                Generic.ShuffleIntoDeck.Invoke(cc.Opponent, ss, cc.Opponent.HandZone.Remove(original));
                        }));
                })
            });

            // REV_961 Elitist Snob.
            cards["REV_961"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (!(s is Minion snob))
                        return;
                    int paladinCards = c.HandZone.Count(p => Cards.IsClassCard(p.Card, CardClass.PALADIN));
                    for (int i = 0; i < paladinCards; i++)
                    {
                        g.OnRandomHappened(true);
                        switch (g.Random.Next(4))
                        {
                            case 0: snob.HasDivineShield = true; break;
                            case 1: snob.HasLifeSteal = true; break;
                            case 2: snob.IsRush = true; break;
                            default: snob.HasTaunt = true; break;
                        }
                    }
                })
            });

            // RLK_117 Incorporeal Corporal.
            cards["RLK_117"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (s is Minion minion && minion.Zone == c.BoardZone)
                            minion.Destroy();
                    })
                }
            });

            // RLK_119 Drakkari Embalmer.
            cards["RLK_119"] = new CardDef(FriendlyUndeadTarget, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (t is Minion target)
                        target[GameTag.REBORN] = 1;
                })
            });

            // The rules text gives two points of Spell Damage.
            cards["RLK_218"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                    Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_218e3"), (IPlayable)s, c))
            });
            cards["RLK_218e"] = new CardDef(new Power());
            cards["RLK_218e2"] = new CardDef(new Power());
            cards["RLK_218e3"] = new CardDef(new Power
            {
                // The real trigger keeps this one-turn marker materialized even when history is disabled.
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    SingleTask = RemoveEnchantmentTask.Task
                }
            });

            // RLK_540 Amorphous Slime.
            cards["RLK_540"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (!(s is Minion slime))
                        return;
                    Minion discarded = M74.RandomOf(g, c.HandZone.OfType<Minion>()
                        .Where(m => m.Card.IsRace(Race.UNDEAD)).ToList());
                    if (discarded == null)
                        return;
                    Generic.DiscardBlock.Invoke(c, discarded);
                    slime[SlimeCard] = discarded.Card.AssetId;
                    Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_540e"), slime, slime, entityId: discarded.Id);
                }),
                DeathrattleTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (!(s is Minion slime) || slime[SlimeCard] <= 0 || c.BoardZone.IsFull)
                        return;
                    Card card = g.ResolveCard(slime[SlimeCard]);
                    if (card == null)
                        return;
                    Minion copy = Entity.FromCard(c, card) as Minion;
                    if (copy != null)
                        Generic.SummonBlock.Invoke(g, copy, -1, s);
                })
            });
            cards["RLK_540e"] = new CardDef(new Power());

            // RLK_550 Rotgill and its attached Deathrattle.
            cards["RLK_550"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    foreach (Minion minion in FriendlyMinions(c).Where(m => m != s).ToArray())
                        M74.Enchant(g, s, minion, "RLK_550e");
                })
            });
            cards["RLK_550e"] = new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, st) =>
                {
                    foreach (Minion minion in FriendlyMinions(c))
                        M74.Enchant(g, s, minion, "RLK_550e2");
                })
            });
            cards["RLK_550e2"] = new CardDef(new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(1))
            });

            // RLK_552 Unliving Champion. The exact snapshot token is RLK_909t (asset 84211).
            cards["RLK_552"] = new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, st) =>
                {
                    if (!UndeadDiedAfterLastTurn(c))
                        return;
                    Summon(g, c, s, "RLK_909t");
                    Summon(g, c, s, "RLK_909t");
                })
            });

            // RLK_591 Bonelord Frostwhisper.
            cards["RLK_591"] = new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, st) =>
                {
                    Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_591e"), (IPlayable)s, c);
                })
            });
            cards["RLK_591e"] = new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, st) =>
                    {
                        if (!(s is Enchantment counter))
                            return;
                        counter[GameTag.TAG_SCRIPT_DATA_NUM_1] = counter.ScriptTag1 + 1;
                        if (counter.ScriptTag1 >= 3)
                            c.Hero.Destroy();
                    })
                }
            });
        }

        private static void CastSecrets(Game g, Controller c, IEntity source, int count)
        {
            for (int i = 0; i < count; i++)
            {
                List<IPlayable> secrets = c.DeckZone
                    .Where(p => p is Spell spell && spell.Card.IsSecret && c.SecretZone.CanAdd((Spell)p))
                    .ToList();
                IPlayable secret = M74.RandomOf(g, secrets);
                if (!(secret is Spell spell))
                    return;
                c.DeckZone.Remove(secret);
                Generic.CastSpell(c, g, spell, null, 0);
            }
        }

        internal static bool BonelordMakesCardFree(IPlayable card) =>
            card.Zone == card.Controller.HandZone && card.Controller.NumCardsPlayedThisTurn == 0 &&
            card.Controller.AppliedEnchantments?.Exists(enchantment => enchantment.Card.Id == "RLK_591e") == true;
    }
}
