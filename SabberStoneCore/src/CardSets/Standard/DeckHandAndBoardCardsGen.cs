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
using SabberStoneCore.Model.Zones;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using M64 = SabberStoneCore.CardSets.Standard.EmeraldDreamMechanics;
using M69 = SabberStoneCore.CardSets.Standard.CardEventCounters;
using M74 = SabberStoneCore.CardSets.Standard.StrangeEnergyMinionsCardsGen;
using M79 = SabberStoneCore.CardSets.Standard.HandAndPlayMechanics;

namespace SabberStoneCore.CardSets.Standard
{
	/// <summary>
	/// fourteen cards that and deferred with a blocker the review of 08.11 refuted. Each one
	/// reuses a mechanism already supported by the engine.
	/// </summary>
	internal static class DeckHandAndBoardCardsGen
	{
		/// <summary>Iso'rath: asset ids of the two devoured cards (0 = none).</summary>
		private const GameTag DevouredOne = (GameTag)91001, DevouredTwo = (GameTag)91002;
		/// <summary>Muradin: entity id of the Hammer he holds.</summary>
		private const GameTag HeldHammer = (GameTag)91003;
		/// <summary>The reward enchantment of Unleash the Colossus is busy with its own extra damage.</summary>
		private const GameTag GorishiBusy = (GameTag)91004;

		private const int Arcane = 1, Fire = 2, Frost = 3, Nature = 4;

		private static readonly Dictionary<PlayReq, int> FriendlyMinionTarget = new Dictionary<PlayReq, int>
		{
			{ PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }
		};

		private static readonly Dictionary<PlayReq, int> FriendlyTarget = new Dictionary<PlayReq, int>
		{
			{ PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }
		};

		private static ISimpleTask GiveCard(string id) => new CustomTask((g, c, s, t, st) => M64.AddCopy(c, s, Cards.FromId(id)));

		/// <summary>Podling hook (Generic.ChangeEntityBlock): the card it turns into costs (2) more.</summary>
		internal static Card PodlingTarget(Game g, IPlayable changed, Card newCard)
		{
			if (changed.Card.Id != "EDR_529" || newCard.Type != CardType.MINION)
				return newCard;
			return M69.RandomMinionOfCost(g, newCard.Cost + 2) ?? newCard;
		}

		private static void Devour(Game g, Controller c, IEntity source)
		{
			var hand = c.Opponent.HandZone.ToList();
			GameTag[] slots = { DevouredOne, DevouredTwo };
			for (int i = 0; i < slots.Length && hand.Count > 0; i++)
			{
				IPlayable card = M74.RandomOf(g, hand);
				hand.Remove(card);
				Generic.RemoveFromZone(c.Opponent, card);
				c.Opponent.SetasideZone.Add(card);
				source[slots[i]] = card.Card.AssetId;
			}
		}

		private static void Return(Controller c, IEntity source)
		{
			foreach (GameTag slot in new[] { DevouredOne, DevouredTwo })
			{
				Card card = source[slot] > 0 ? Cards.FromAssetId(source[slot]) : null;
				if (card != null)
					Generic.AddHandPhase(c.Opponent, Entity.FromCard(c.Opponent, card));
			}
		}

		/// <summary>Spells of one school cast in this stage; a bit per school on the stage entity.</summary>
		private static CardDef SchoolStage(string next, ISimpleTask reward) => new CardDef(new Power
		{
			Trigger = new Trigger(TriggerType.AFTER_CAST)
			{
				TriggerSource = TriggerSource.FRIENDLY,
				SingleTask = new CustomTask((g, c, s, t, st) =>
				{
					if (!(s is Spell quest) || t == null || t == quest)
						return;
					int school = t.Card[GameTag.SPELL_SCHOOL];
					if (school != Arcane && school != Fire && school != Frost)
						return;
					int bit = 1 << school;
					if ((quest[M64.QuestData] & bit) != 0)
						return;
					quest[M64.QuestData] |= bit;
					M64.QuestlineProgress(g, c, quest, 1, next, reward);
				})
			}
		});

		private static Card SpellCostingUpTo4(Card p) => p.Type == CardType.SPELL && p.Cost <= 4 ? p : null;

		/// <summary>The three-option Discover of a Beast with a given Attack (any class); the pick costs (2).</summary>
		private static void DiscoverBeast(Game g, Controller c, IEntity source, int attack)
		{
			Card[] choices = M64.DiscoverChoices(g, c, p => p.Type == CardType.MINION && p.IsRace(Race.BEAST) && p.ATK == attack, true);
			if (choices.Length == 0)
				return;
			Generic.CreateChoiceCards.Invoke(c, source, null, ChoiceType.GENERAL, ChoiceAction.HAND, choices,
				new CustomTask((g2, c2, s2, t2, st2) =>
				{
					if (t2?.Zone is HandZone)
						Effects.SetCost(2).ApplyTo(t2);
				}));
		}

		internal static void AddAll(IDictionary<string, CardDef> cards)
		{
			// [EDR_525] Barbed Thorn - Choose One - Gain Poisonous this turn; or Gain "Deathrattle: Deal 2 damage to all enemies."
			// The options run with the weapon as their source (Playable.ActivateTask), so they enchant the weapon.
			cards["EDR_525"] = new CardDef(new Power());
			cards["EDR_525A"] = new CardDef(new Power { PowerTask = new AddEnchantmentTask("EDR_525e1", EntityType.SOURCE) });
			cards["EDR_525B"] = new CardDef(new Power { PowerTask = new AddEnchantmentTask("EDR_525e", EntityType.SOURCE) });
			cards["EDR_525e1"] = new CardDef(new Power
			{
				Enchant = new Enchant(new Effect(GameTag.POISONOUS, EffectOperator.SET, 1)) { IsOneTurnEffect = true }
			});
			cards["EDR_525e"] = new CardDef(new Power
			{
				DeathrattleTask = new CustomTask((g, c, s, t, st) =>
				{
					Controller enemy = c.Opponent;
					foreach (ICharacter victim in enemy.BoardZone.GetAll().Where(m => !m.Untouchable).Cast<ICharacter>()
						.Concat(new[] { enemy.Hero }).ToArray())
						Generic.DamageCharFunc.Invoke((IPlayable)s, victim, 2, false);
				})
			});

			// [CATA_481] Iso'rath - Battlecry: Devour 2 random cards from the opponent's hand, then go Dormant for 2 turns.
			// Deathrattle: Return them.
			cards["CATA_481"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					Devour(g, c, s);
					if (s is Minion iso && iso.Zone == c.BoardZone)
						DormantMechanics.PutToSleep(iso, 2);
				}),
				DeathrattleTask = new CustomTask((g, c, s, t, st) => Return(c, s))
			});
			cards["CATA_481e"] = new CardDef();

			// [TOY_822] Silk Stitching - Choose a friendly minion. Discover a spell that costs (4) or less for it to cast
			// when it dies.
			cards["TOY_822"] = new CardDef(FriendlyMinionTarget, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (!(t is Minion minion))
						return;
					Card[] choices = M64.DiscoverChoices(g, c, p => SpellCostingUpTo4(p) != null);
					if (choices.Length == 0)
						return;
					int minionId = minion.Id;
					Generic.CreateChoiceCards.Invoke(c, s, null, ChoiceType.GENERAL, ChoiceAction.STACK, choices,
						new CustomTask((g2, c2, s2, t2, st2) =>
						{
							if (t2 != null && g2.IdEntityDic.TryGetValue(minionId, out IPlayable chosen) && chosen.Zone == c2.BoardZone)
								M74.Enchant(g2, s2, chosen, "TOY_822e", t2.Card.AssetId);
						}));
				})
			});
			cards["TOY_822e"] = CastOnDeath();

			// [CATA_563] Crackling Cloudstrider - Battlecry: Choose a spell in your hand that costs (4) or less to absorb.
			// Deathrattle: Cast it.
			cards["CATA_563"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
					M79.ChooseInHand(c, s, c.HandZone.Where(p => p is Spell && p.Card.Cost <= 4).ToList(),
						(g2, c2, s2, picked) =>
						{
							int asset = picked.Card.AssetId;
							Generic.RemoveFromZone(c2, picked);
							c2.SetasideZone.Add(picked);
							if (s2 is Minion strider && strider.Zone == c2.BoardZone)
								M74.Enchant(g2, s2, strider, "CATA_563e2", asset);
						}))
			});
			cards["CATA_563e2"] = CastOnDeath();

			// [GDB_136] Exarch Hataaru - Battlecry: Discover a spell and reduce its Cost by (1). If you play it this turn,
			// repeat this effect.
			cards["GDB_136"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) => M79.HataaruDiscover(g, c, s))
			});
			cards["GDB_136e"] = new CardDef();

			// [TLC_442] Submerged Map - Discover a Murloc. If you play it this turn, also pick one of the others.
			cards["TLC_442"] = HandAndPlayCardsGen.Map((g, c) => p => p.Type == CardType.MINION && p.IsRace(Race.MURLOC));
			cards["TLC_442e"] = new CardDef();

			// [TIME_214] Flux Revenant - Taunt. Whenever you would damage this with a Nature spell, it gains +2/+1 instead.
			cards["TIME_214"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.PREDAMAGE)
				{
					TriggerSource = TriggerSource.SELF,
					FastExecution = true,
					SingleTask = new CustomTask((g, c, s, t, st) =>
					{
						EventMetaData damage = g.CurrentEventData;
						if (damage == null || damage.EventNumber <= 0 || !(damage.EventSource is Spell spell) ||
							spell.Controller != s.Controller || spell.Card[GameTag.SPELL_SCHOOL] != Nature)
							return;
						damage.EventNumber = 0;
						M74.Enchant(g, s, s, "TIME_214e");
					})
				}
			});
			cards["TIME_214e"] = new CardDef(new Power { Enchant = new Enchant(Effects.Attack_N(2), Effects.Health_N(1)) });

			// [EDR_529] Plucky Podling - If this would transform into a minion, it transforms into one that costs (2) more.
			// The effect lives in Generic.ChangeEntityBlock (DeckHandAndBoardCardsGen.PodlingTarget).
			cards["EDR_529"] = new CardDef();

			// [TIME_209] Muradin, High King - Fabled, Rush. Battlecry: Bring the High King's Hammer to ME!
			// Deathrattle: Add it to your hand.
			cards["TIME_209"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					IPlayable hammer = c.DeckZone.FirstOrDefault(p => p.Card.Id == "TIME_209t");
					if (hammer == null || !(s is Minion muradin) || muradin.Zone != c.BoardZone)
						return;
					Generic.RemoveFromZone(c, hammer);
					c.SetasideZone.Add(hammer);
					muradin[HeldHammer] = hammer.Id;
					Effects.Attack_N(((Weapon)hammer).AttackDamage).ApplyTo(muradin);
					Effects.Health_N(((Weapon)hammer).Durability).ApplyTo(muradin);
				}),
				DeathrattleTask = new CustomTask((g, c, s, t, st) =>
				{
					if (g.IdEntityDic.TryGetValue(s[HeldHammer], out IPlayable hammer) && hammer.Zone == c.SetasideZone)
					{
						c.SetasideZone.Remove(hammer);
						Generic.AddHandPhase(c, hammer);
					}
				})
			});
			cards["TIME_209e"] = new CardDef();
			// [TIME_209t] High King's Hammer - Windfury. Deathrattle: Shuffle this into your deck with +2 Attack permanently.
			cards["TIME_209t"] = new CardDef(new Power
			{
				DeathrattleTask = new CustomTask((g, c, s, t, st) =>
				{
					if (!(s is Weapon dead))
						return;
					var again = (Weapon)Entity.FromCard(c, dead.Card);
					Effects.Attack_N(dead.AttackDamage - dead.Card.ATK + 2).ApplyTo(again);
					Generic.ShuffleIntoDeck.Invoke(c, s, again);
				})
			});
			// [TIME_209t2] Avatar Form - Give a friendly character +2 Attack and "After this attacks, deal 2 damage to all
			// enemies" this turn.
			cards["TIME_209t2"] = new CardDef(FriendlyTarget, new Power
			{
				PowerTask = new AddEnchantmentTask("TIME_209t2e", EntityType.TARGET)
			});
			cards["TIME_209t2e"] = new CardDef(new Power
			{
				Enchant = new Enchant(Effects.Attack_N(2)) { IsOneTurnEffect = true },
				Trigger = new Trigger(TriggerType.AFTER_ATTACK)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((g, c, s, t, st) =>
					{
						if (!(s is Enchantment e) || !ReferenceEquals(e.Target, t))
							return;
						Controller enemy = c.Opponent;
						foreach (ICharacter victim in enemy.BoardZone.GetAll().Where(m => !m.Untouchable).Cast<ICharacter>()
							.Concat(new[] { enemy.Hero }).ToArray())
							Generic.DamageCharFunc.Invoke((IPlayable)e.Target, victim, 2, false);
					})
				}
			});

			// Another Velen in the history is skipped: its Deathrattle would trigger this one again without end (Regression: ).
			// [GDB_131] Velen, Leader of the Exiled - Taunt. Deathrattle: Trigger the Battlecries and Deathrattles of all other
			// Draenei you played this game.
			cards["GDB_131"] = new CardDef(new Power
			{
				DeathrattleTask = new CustomTask((g, c, s, t, st) =>
				{
					Card[] played = c.PlayHistory.Where(h => h.SourceCard != null && h.SourceId != s.Id && h.SourceCard.Id != "GDB_131" &&
						h.SourceCard.Type == CardType.MINION && h.SourceCard.IsRace(Race.DRAENEI))
						.Select(h => h.SourceCard).ToArray();
					foreach (Card card in played)
					{
						var entity = (Playable)Entity.FromCard(c, card, new EntityData { { GameTag.CREATOR, s.Id } }, c.SetasideZone);
						if (card[GameTag.BATTLECRY] == 1)
						{
							ICharacter target = entity.GetRandomValidTarget();
							if (!card.MustHaveTargetToPlay || target != null)
							{
								g.TaskQueue.StartEvent();
								entity.ActivateTask(PowerActivation.POWER, target, 0, (IPlayable)s);
								g.ProcessTasks();
								g.TaskQueue.EndEvent();
								g.DeathProcessingAndAuraUpdate();
							}
						}
						if (card.Deathrattle)
						{
							g.TaskQueue.StartEvent();
							entity.ActivateTask(PowerActivation.DEATHRATTLE);
							g.ProcessTasks();
							g.TaskQueue.EndEvent();
							g.DeathProcessingAndAuraUpdate();
						}
					}
					// Only the current player answers a choice in the engine: a Discover replayed on the opponent's turn
					// (Battle Vicar) is picked at random, as Griftah's (AutoPick).
					while (g.CurrentPlayer != c && c.Choice != null)
						Generic.ChoicePick(c, g, c.Choice.Choices.Choose(g.Random));
				})
			});

			// [TLC_631] Unleash the Colossus - Quest: Deal exactly 2 damage to an enemy on your turn, 12 times.
			// Reward: Gorishi Colossus.
			cards["TLC_631"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.DEAL_DAMAGE)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					FastExecution = true,
					SingleTask = new CustomTask((g, c, s, t, st) =>
					{
						EventMetaData damage = g.CurrentEventData;
						if (g.CurrentPlayer == c && damage != null && damage.EventNumber == 2 &&
							damage.EventTarget != null && damage.EventTarget.Controller != c)
							new QuestProgressTask("TLC_631t").Process(g, c, s, null);
					})
				}
			});
			// [TLC_631t] Gorishi Colossus - Battlecry: For the rest of the game, whenever you deal exactly 2 damage to an
			// enemy, deal 2 more.
			cards["TLC_631t"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
					Generic.AddEnchantmentBlock(g, Cards.FromId("TLC_631e"), (IPlayable)s, c))
			});
			cards["TLC_631e"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.DEAL_DAMAGE)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					FastExecution = true,
					SingleTask = new CustomTask((g, c, s, t, st) =>
					{
						EventMetaData damage = g.CurrentEventData;
						if (c[GorishiBusy] != 0 || damage == null || damage.EventNumber != 2 ||
							damage.EventSource == null || !(damage.EventTarget is ICharacter victim) ||
							victim.Controller == c || victim.IsDead)
							return;
						IPlayable source = damage.EventSource;
						c[GorishiBusy] = 1;
						try
						{
							Generic.DamageCharFunc.Invoke(source, victim, 2, false);
						}
						finally
						{
							c.NativeTags.Remove(GorishiBusy);
						}
					})
				}
			});

			// [TLC_830] The Food Chain - Quest: Play a 1, 3, 5, and 7-Attack Beast. Reward: Shokk.
			cards["TLC_830"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new QuestProgressTask(GiveCard("TLC_830t"), (quest, t) =>
					{
						if (!(t is Minion beast) || !beast.IsRace(Race.BEAST))
							return 0;
						int i = Array.IndexOf(new[] { 1, 3, 5, 7 }, beast.AttackDamage);
						if (i < 0 || (quest[M64.QuestData] & (1 << i)) != 0)
							return 0;
						quest[M64.QuestData] |= 1 << i;
						return 1;
					})
				}
			});
			// [TLC_830t] Shokk, Jungle Tyrant - Rush. Battlecry: Discover any 8, 6, and 4-Attack Beast. Set their Costs to (2).
			cards["TLC_830t"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					foreach (int attack in new[] { 8, 6, 4 })
						DiscoverBeast(g, c, s, attack);
				})
			});

			// [SW_450] Sorcerer's Gambit - Questline: Cast a Fire, Frost, and Arcane spell. Reward: Draw a spell.
			cards["SW_450"] = SchoolStage("SW_450t", new CustomTask((g, c, s, t, st) =>
				M74.DrawWhere(g, c, p => p.Card.Type == CardType.SPELL)));
			// [SW_450t] Stall for Time - Reward: Discover a spell.
			cards["SW_450t"] = SchoolStage("SW_450t2", new CustomTask((g, c, s, t, st) =>
			{
				Card[] choices = M64.DiscoverChoices(g, c, p => p.Type == CardType.SPELL);
				if (choices.Length > 0)
					Generic.CreateChoiceCards.Invoke(c, s, null, ChoiceType.GENERAL, ChoiceAction.HAND, choices, null);
			}));
			// [SW_450t2] Reach the Portal Room - Reward: Arcanist Dawngrasp.
			cards["SW_450t2"] = SchoolStage(null, GiveCard("SW_450t4"));
			// [SW_450t4] Arcanist Dawngrasp - Battlecry: For the rest of the game, you have Spell Damage +3.
			cards["SW_450t4"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
					Generic.AddEnchantmentBlock(g, Cards.FromId("SW_450t4e"), (IPlayable)s, c))
			});
			cards["SW_450t4e"] = new CardDef(new Power
			{
				Aura = new Aura(AuraType.CONTROLLER, new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 3))
			});

			// [EDR_517] Q'onzu - Battlecry: Discover a spell. Choose to keep it or put it on top of your opponent's deck.
			cards["EDR_517"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					Card[] choices = M64.DiscoverChoices(g, c, p => p.Type == CardType.SPELL);
					if (choices.Length == 0)
						return;
					Generic.CreateChoiceCards.Invoke(c, s, null, ChoiceType.GENERAL, ChoiceAction.HAND, choices,
						new CustomTask((g2, c2, s2, t2, st2) =>
						{
							if (!(t2?.Zone is HandZone))
								return;
							int spellId = t2.Id;
							Generic.CreateChoiceCards.Invoke(c2, s2, null, ChoiceType.GENERAL, ChoiceAction.STACK,
								new[] { Cards.FromId("EDR_517A"), Cards.FromId("EDR_517B") },
								new CustomTask((g3, c3, s3, t3, st3) =>
								{
									if (t3.Card.Id != "EDR_517B" || !g3.IdEntityDic.TryGetValue(spellId, out IPlayable spell) ||
										spell.Zone != c3.HandZone)
										return;
									Generic.RemoveFromZone(c3, spell);
									spell.Controller = c3.Opponent;
									c3.Opponent.DeckZone.Add(spell);
								}));
						}));
				})
			});
			cards["EDR_517A"] = new CardDef();
			cards["EDR_517B"] = new CardDef();
		}

		/// <summary>"Cast {0} when the minion dies": the spell (asset id in script data 1) is cast at a random target.</summary>
		private static CardDef CastOnDeath() => new CardDef(new Power
		{
			DeathrattleTask = new CustomTask((g, c, s, t, st) =>
			{
				Card spell = t != null ? Cards.FromAssetId(t[GameTag.TAG_SCRIPT_DATA_NUM_1]) : null;
				if (spell != null)
					M69.Recast(g, c, s, spell, false);
			})
		});
	}
}
