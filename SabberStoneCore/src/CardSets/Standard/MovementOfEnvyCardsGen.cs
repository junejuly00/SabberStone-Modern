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
using M85 = SabberStoneCore.CardSets.Standard.BreakingOutMechanics;

namespace SabberStoneCore.CardSets.Standard
{
	/// <summary>
	/// family B: Discover, pools and long-lasting effects. Rules from the snapshot text and replays
	///
	/// </summary>
	internal static class MovementOfEnvyCardsGen
	{
		private const int Arcane = 1, Nature = 4;   // SPELL_SCHOOL tag values (SpellSchoolMetadata)

		private static void Offer(Controller c, IEntity source, Card[] choices, ChoiceAction action, ISimpleTask afterPick = null)
		{
			if (choices.Length > 0)
				Generic.CreateChoiceCards.Invoke(c, source, null, ChoiceType.GENERAL, action, choices, afterPick);
		}

		/// <summary>Discover from the native pool; the pick goes to the hand, <paramref name="onPicked"/> gets it (null when it was lost).</summary>
		private static void DiscoverToHand(Game g, Controller c, IEntity s, Func<Card, bool> filter,
			Action<Game, Controller, IEntity, IPlayable> onPicked, IEnumerable<Card> pool = null)
		{
			Card[] offers = M64.DiscoverChoices(g, c, filter, pool: pool);
			Offer(c, s, offers, ChoiceAction.HAND, new CustomTask((g2, c2, s2, t2, st2) =>
				onPicked?.Invoke(g2, c2, s2, t2 != null && t2.Zone is HandZone ? t2 : null)));
		}

		private static bool IsSpell(Card p) => p.Type == CardType.SPELL;

		// ------------------------------------------------------------------
		// Symphony of Sins: the seven Movements
		// ------------------------------------------------------------------

		private static readonly string[] Movements =
			{ "ETC_085t", "ETC_085t2", "ETC_085t3", "ETC_085t4", "ETC_085t6", "ETC_085t7", "ETC_085t8" };

		/// <summary>Gluttony: one random minion in the hand, one in the deck and one on the battlefield get +6/+6.</summary>
		private static void Gluttony(Game g, Controller c, IEntity s)
		{
			foreach (List<IPlayable> group in new[]
			{
				c.HandZone.Where(p => p.Card.Type == CardType.MINION).ToList(),
				c.DeckZone.Where(p => p.Card.Type == CardType.MINION).ToList(),
				c.BoardZone.Where(m => !(m is Location) && !m.ToBeDestroyed).Cast<IPlayable>().ToList()
			})
				M74.Enchant(g, s, M74.RandomOf(g, group), "ETC_085e2");
		}

		/// <summary>Envy: the top 6 cards of the opponent's deck are removed (replays: they end in the graveyard zone).</summary>
		private static void Envy(Controller c)
		{
			DeckZone deck = c.Opponent.DeckZone;
			for (int i = 0; i < 6 && deck.Count > 0; i++)
				deck.Remove(deck.TopCard);
		}

		/// <summary>Pride: draw the highest-Cost minion of the deck (ties at random); it costs (6) less.</summary>
		private static void Pride(Game g, Controller c, IEntity s)
		{
			List<IPlayable> minions = c.DeckZone.Where(p => p.Card.Type == CardType.MINION).ToList();
			if (minions.Count == 0)
				return;
			int top = minions.Max(p => p.Cost);
			IPlayable drawn = Generic.Draw(c, M74.RandomOf(g, minions.Where(p => p.Cost == top).ToList()));
			if (drawn != null && drawn.Zone is HandZone)
				M74.Enchant(g, s, drawn, "ETC_085e");
		}

		// ------------------------------------------------------------------
		// Spirit of the Badlands: Mirage turns into a minion of the deck at the start of every turn of its owner.
		// ------------------------------------------------------------------

		internal static bool DeckStartedWithoutDuplicates(Controller c)
		{
			var ids = new List<string>();
			foreach (int id in c.StartingDeckIds)
				if (c.Game.IdEntityDic.TryGetValue(id, out IPlayable p))
					ids.Add(p.Card.Id);
			return ids.Count == ids.Distinct().Count();
		}

		/// <summary>Mirage (hand): becomes a copy of a random minion of the deck and keeps the transforming enchantment.</summary>
		private static void Morph(Game g, Controller c, IPlayable mirage)
		{
			if (mirage == null || mirage.Zone?.Type != Zone.HAND)
				return;
			IPlayable pick = M74.RandomOf(g, c.DeckZone.Where(p => p.Card.Type == CardType.MINION).ToList());
			if (pick == null)
				return;
			mirage = Generic.ChangeEntityBlock(c, mirage, pick.Card, false);
			if (!mirage.AppliedEnchantments?.Any(e => e.Card.Id == "WW_337e") ?? true)
				Generic.AddEnchantmentBlock(g, Cards.FromId("WW_337e"), mirage, mirage);
		}

		// ------------------------------------------------------------------
		// Marin the Manager: the four treasures
		// ------------------------------------------------------------------

		private static readonly string[] Treasures = { "VAC_702t", "VAC_702t2", "VAC_702t3", "VAC_702t4" };

		// ------------------------------------------------------------------
		// Rangari Scout: engine hook, called once a Discover pick is resolved (Choose.ChoicePick and the deck Discovers).
		// ------------------------------------------------------------------

		/// <summary>The picked card of a Discover is in its new place: every Rangari Scout on the board copies it into the hand.</summary>
		internal static void OnDiscovered(Game g, Controller c, IPlayable picked)
		{
			if (picked == null)
				return;
			TlcCardsGen.OnDiscovered(g, c, picked);
			List<Minion> scouts = null;
			foreach (Minion m in c.BoardZone)
				if (m.Card.Id == "GDB_841" && !m.IsSilenced)
					(scouts ??= new List<Minion>()).Add(m);
			if (scouts == null)
				return;
			foreach (Minion scout in scouts)
				new CopyTask(EntityType.TARGET, Zone.HAND).Process(g, c, scout, picked, null);
		}

		// ------------------------------------------------------------------
		// Storm the Gates: a custom Zombeast (BuildABeast) that costs (3) less
		// ------------------------------------------------------------------

		private static readonly Race[] Races = Enum.GetValues(typeof(Race)).Cast<Race>()
			.Where(r => r != Race.INVALID && r != Race.ALL).ToArray();

		private static bool IsBeastOrUndead(Card p) => p.IsRace(Race.BEAST) || p.IsRace(Race.UNDEAD);

		internal static CardDef GoldenKobold() => new CardDef(new Power
		{
			PowerTask = new CustomTask((g, c, s, t, st) =>
			{
				int count = c.HandZone.Count;
				foreach (IPlayable card in c.HandZone.ToList())
					Generic.RemoveFromZone(c, card);
				for (int i = 0; i < count; i++)
				{
					Card legendary = M63.RandomCard(g, p => p.Type == CardType.MINION && p.Rarity == Rarity.LEGENDARY);
					IPlayable added = legendary == null ? null : M64.AddCopy(c, s, legendary);
					if (added != null)
						M85.ReduceCost(g, s, added, 1);
				}
			})
		});

		internal static void AddAll(IDictionary<string, CardDef> cards)
		{
			// [ETC_085] Symphony of Sins - Discover and play a Movement. Shuffle the other 6 into your deck.
			// Replays: three of the seven Movements are offered, the pick is played, the other six (also the two not
			// offered) are shuffled into the deck afterwards.
			cards["ETC_085"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					var pool = Movements.Select(Cards.FromId).ToList();
					var offers = new List<Card>();
					while (offers.Count < 3)
					{
						int i = g.Random.Next(pool.Count);
						offers.Add(pool[i]);
						pool.RemoveAt(i);
					}
					g.OnRandomHappened(true);
					Offer(c, s, offers.ToArray(), ChoiceAction.CAST, new CustomTask((g2, c2, s2, t2, st2) =>
					{
						foreach (string id in Movements)
							if (id != t2.Card.Id)
								Generic.ShuffleIntoDeck.Invoke(c2, s2, Entity.FromCard(c2, Cards.FromId(id)));
					}));
				})
			});
			cards["ETC_085e"] = new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(6)) });
			cards["ETC_085e2"] = new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(6)) });
			// [ETC_085t] Movement of Envy - Remove the top 6 cards from your opponent's deck.
			cards["ETC_085t"] = new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, st) => Envy(c)) });
			// [ETC_085t2] Movement of Pride - Draw your highest Cost minion. Reduce its Cost by (6).
			cards["ETC_085t2"] = new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, st) => Pride(g, c, s)) });
			// [ETC_085t3] Movement of Wrath - Deal $6 damage to all characters.
			cards["ETC_085t3"] = new CardDef(new Power { PowerTask = new DamageTask(6, EntityType.ALL, true) });
			// [ETC_085t4] Movement of Gluttony - Give a random minion in your hand, deck, and battlefield +6/+6.
			cards["ETC_085t4"] = new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, st) => Gluttony(g, c, s)) });
			// [ETC_085t6] Movement of Desire - Lifesteal. Deal $6 damage to the enemy hero.
			cards["ETC_085t6"] = new CardDef(new Power { PowerTask = new DamageTask(6, EntityType.OP_HERO, true) });
			// [ETC_085t7] Movement of Greed - Draw 6 cards.
			cards["ETC_085t7"] = new CardDef(new Power { PowerTask = new DrawTask(6) });
			// [ETC_085t8] Movement of Sloth - Summon a 6/6 Demon with Taunt and Reborn.
			cards["ETC_085t8"] = new CardDef(new Power { PowerTask = new SummonTask("ETC_t8t") });
			cards["ETC_t8t"] = new CardDef();

			// [TIME_857] Alter Time - Discover two Arcane spells from the past. They cost (2) less.
			// Replays: two consecutive Discovers over the Wild-only Arcane spells, each pick gets Cost - 2 (GBL_002e).
			cards["TIME_857"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					Func<Card, bool> arcane = p => IsSpell(p) && p[GameTag.SPELL_SCHOOL] == Arcane;
					IEnumerable<Card> past = DarkGiftCardsGen.PastPool();
					DiscoverToHand(g, c, s, arcane, (g2, c2, s2, first) =>
					{
						if (first != null)
							M85.ReduceCost(g2, s2, first, 2);
						DiscoverToHand(g2, c2, s2, arcane, (g3, c3, s3, second) =>
						{
							if (second != null)
								M85.ReduceCost(g3, s3, second, 2);
						}, past);
					}, past);
				})
			});

			// [RLK_546] Vast Wisdom - Discover two spells that cost (3) or less. Swap their Costs.
			// Replays: two Discovers; the first pick (cost 2) became 1, the second (cost 1) became 2.
			cards["RLK_546"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					Func<Card, bool> cheap = p => IsSpell(p) && p.Cost <= 3;
					DiscoverToHand(g, c, s, cheap, (g2, c2, s2, picked) =>
					{
						// The second pick may happen in a clone of the game, so remember the id and not the card itself.
						int firstId = picked?.Id ?? 0;
						DiscoverToHand(g2, c2, s2, cheap, (g3, c3, s3, second) =>
						{
							if (second == null || !g3.IdEntityDic.TryGetValue(firstId, out IPlayable first))
								return;
							int a = first.Cost, b = second.Cost;
							Generic.AddEnchantmentBlock(g3, Cards.FromId("RLK_546e"), (IPlayable)s3, first, b);
							Generic.AddEnchantmentBlock(g3, Cards.FromId("RLK_546e"), (IPlayable)s3, second, a);
						});
					});
				})
			});
			cards["RLK_546e"] = new CardDef(new Power { Enchant = new Enchant(Effects.SetCost(0)) { UseScriptTag = true } });

			// [TTN_955] Lifebinder's Gift - Choose One - Get 2 random Nature spells; or Reduce the Cost of spells in your hand by (1).
			cards["TTN_955"] = new CardDef(new Power());
			cards["TTN_955A"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					for (int i = 0; i < 2; i++)
						M85.AddToHand(c, s, M63.RandomCard(g, p => IsSpell(p) && p[GameTag.SPELL_SCHOOL] == Nature));
				})
			});
			cards["TTN_955B"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					foreach (IPlayable spell in c.HandZone.Where(p => p.Card.Type == CardType.SPELL).ToList())
						M74.Enchant(g, s, spell, "TTN_955Be");
				})
			});
			cards["TTN_955Be"] = new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(1)) });

			// [ETC_206] Infinitize the Maxitude - Discover a spell. Reduce its Cost by (1). Finale: Return this to your hand at end of turn.
			// Replays: ETC_206e2 (Costs (1) less) on the pick; the Finale puts ETC_206e on the player, which at the end of
			// the turn creates a new copy in the hand and goes away.
			cards["ETC_206"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					DiscoverToHand(g, c, s, IsSpell, (g2, c2, s2, picked) =>
					{
						if (picked != null)
							M74.Enchant(g2, s2, picked, "ETC_206e2");
					});
					if (s is Playable p && p.WasFinale)
						M74.Enchant(g, s, c, "ETC_206e");
				})
			});
			cards["ETC_206e"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_END)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((g, c, s, t, st) =>
					{
						EmeraldDreamMechanics.AddCopy(c, s, Cards.FromId("ETC_206"));
						((Enchantment)s).Remove();
					})
				}
			});
			cards["ETC_206e2"] = new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(1)) });

			// [WW_337] Spirit of the Badlands - Battlecry: If your deck started with no duplicates, get a permanent Mirage.
			cards["WW_337"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (DeckStartedWithoutDuplicates(c))
						M85.AddToHand(c, s, Cards.FromId("WW_337t"));
				})
			});
			// [WW_337t] Mirage - At the start of your turn, transform into a copy of a minion in your deck. (This stays in your hand.)
			// Replays: it turns into a minion of the deck at the start of each of its owner's turns and keeps WW_337e,
			// which does the same on the next turn (as Larva SC_003t).
			cards["WW_337t"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_START)
				{
					TriggerActivation = TriggerActivation.HAND,
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((g, c, s, t, st) => Morph(g, c, (IPlayable)s))
				}
			});
			cards["WW_337e"] = new CardDef(new Power
			{
				Enchant = new Enchant(GameTag.SHIFTING_MINION, EffectOperator.SET, 1) { RemoveWhenPlayed = true },
				Trigger = new Trigger(TriggerType.TURN_START)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((g, c, s, t, st) =>
					{
						if (s is Enchantment e && e.Target is IPlayable mirage && mirage.Card.Id != "WW_337t")
							Morph(g, c, mirage);
					})
				}
			});

			// [TIME_612] Blood Draw - Discover a spell. This costs Health instead of Mana.
			// Replays: the hero is damaged by the card's own Cost; the picked spell has no cost change.
			cards["TIME_612"] = new CardDef(new Power
			{
				PowerTask = M63.Discover(IsSpell),
				Aura = new AdaptiveEffect(new SelfCondition(_ => true), GameTag.CARD_COSTS_HEALTH)
			});

			// [VAC_702] Marin the Manager - Battlecry: Choose a fantastic treasure. Shuffle the other 3 into your deck.
			cards["VAC_702"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) => Offer(c, s, Treasures.Select(Cards.FromId).ToArray(), ChoiceAction.HAND,
					new CustomTask((g2, c2, s2, t2, st2) =>
					{
						foreach (int id in c2.Choice.Choices.ToList())
							if (id != t2.Id)
								Generic.ShuffleIntoDeck.Invoke(c2, s2, Entity.FromCard(c2, g2.IdEntityDic[id].Card));
					})))
			});
			// [VAC_702t] Zarog's Crown - Discover a Legendary minion. Summon two copies of it.
			cards["VAC_702t"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) => Offer(c, s,
					M64.DiscoverChoices(g, c, p => p.Type == CardType.MINION && p.Rarity == Rarity.LEGENDARY), ChoiceAction.HAND,
					new CustomTask((g2, c2, s2, t2, st2) =>
					{
						for (int i = 0; i < 2; i++)
							M85.Summon(g2, c2, s2, t2.Card);
					})))
			});
			// [VAC_702t2] Tolin's Goblet - Draw a card. Fill your hand with copies of it.
			cards["VAC_702t2"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					IPlayable drawn = Generic.Draw(c);
					if (drawn == null || !(drawn.Zone is HandZone))
						return;
					while (!c.HandZone.IsFull)
						new CopyTask(EntityType.TARGET, Zone.HAND).Process(g, c, s, drawn, null);
				})
			});
			// [VAC_702t3] Wondrous Wand - Draw 3 cards. Set their Cost to (1).
			cards["VAC_702t3"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					for (int i = 0; i < 3; i++)
					{
						IPlayable drawn = Generic.Draw(c);
						if (drawn != null && drawn.Zone is HandZone)
							Effects.SetCost(1).ApplyTo(drawn);
					}
				})
			});
			// [VAC_702t4] Golden Kobold - Taunt. Battlecry: Replace your hand with Legendary minions. They cost (1) less.
			cards["VAC_702t4"] = GoldenKobold();

			// [AV_317] Tamsin's Phylactery - Discover a friendly Deathrattle minion that died this game. Give your minions its Deathrattle.
			// Replays: the pick goes to the hand, every friendly minion gets AV_317e (TAG_SCRIPT_DATA_NUM_1 = the pick).
			cards["AV_317"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					List<Card> dead = c.GraveyardZone.OfType<Minion>().Where(m => !(m is Location) && m.Card.Deathrattle)
						.Select(m => m.Card).GroupBy(card => card.Id).Select(grp => grp.First()).ToList();
					var offers = new List<Card>();
					while (offers.Count < 3 && dead.Count > 0)
					{
						int i = g.Random.Next(dead.Count);
						offers.Add(dead[i]);
						dead.RemoveAt(i);
					}
					if (offers.Count == 0)
						return;
					g.OnRandomHappened(true);
					Offer(c, s, offers.ToArray(), ChoiceAction.HAND, new CustomTask((g2, c2, s2, t2, st2) =>
					{
						foreach (Minion minion in c2.BoardZone.Where(m => !(m is Location)).ToList())
							Generic.AddEnchantmentBlock(g2, Cards.FromId("AV_317e"), (IPlayable)s2, minion, -1, -1, t2.Id);
					}));
				})
			});
			cards["AV_317e"] = new CardDef(new Power { DeathrattleTask = ActivateCapturedDeathrattleTask.Task });

			// [TSC_069] Amalgam of the Deep - Battlecry: Choose a friendly minion. Discover a minion of the same minion type.
			cards["TSC_069"] = new CardDef(M74.FriendlyMinionIfAvailable, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (!(t is Minion chosen))
						return;
					Card cc = chosen.Card;
					// A card of type ALL (Amalgam) is every type; a minion without a type shares none.
					Func<Card, bool> sameType = p => p.Type == CardType.MINION && Races.Any(r => cc.IsRace(r) && p.IsRace(r));
					DiscoverToHand(g, c, s, sameType, null);
				})
			});

			// [YOG_511] Runes of Darkness - Discover a weapon. Spend 3 Corpses to give it +1/+1.
			cards["YOG_511"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
					DiscoverToHand(g, c, s, p => p.Type == CardType.WEAPON, (g2, c2, s2, picked) =>
					{
						if (picked != null && c2.TrySpendCorpses(3))
							M74.Enchant(g2, s2, picked, "YOG_511e");
					}))
			});
			cards["YOG_511e"] = new CardDef(new Power
			{
				Enchant = new Enchant(Effects.Attack_N(1), new Effect(GameTag.DURABILITY, EffectOperator.ADD, 1))
			});

			// [WORK_070] Soul Searching - Discover a card from your deck. Spend 5 Corpses to copy it.
			cards["WORK_070"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
					M64.DiscoverFromDeck(g, c, s, p => true, (g2, c2, s2, drawn) =>
					{
						if (c2.TrySpendCorpses(5))
							new CopyTask(EntityType.TARGET, Zone.HAND).Process(g2, c2, s2, drawn, null);
					}))
			});

			// [GDB_841] Rangari Scout - After you Discover a card, get a copy of it. (Engine hook: OnDiscovered.)
			cards["GDB_841"] = new CardDef();

			// [TLC_EVENT_400] Storm the Gates - Sidequest: Play 3 Beasts or Undead. Reward: Craft a custom Zombeast. It costs (3) less.
			cards["TLC_EVENT_400"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					Condition = new SelfCondition(p => p is Minion m && IsBeastOrUndead(m.Card)),
					SingleTask = new QuestProgressTask(new CustomTask((g, c, s, t, st) =>
					{
						SpecificTask.BuildABeast.Process(g, c, s, null, null);
						M64.LastChoice(c).AfterChooseTask = new CustomTask((g2, c2, s2, t2, st2) =>
						{
							IPlayable zombeast = c2.HandZone.LastOrDefault();
							if (zombeast != null && zombeast[GameTag.MODULAR_ENTITY_PART_1] > 0)
								M85.ReduceCost(g2, s2, zombeast, 3);
						});
					}))
				}
			});
		}
	}
}
