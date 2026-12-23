// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Standard
{
	/// <summary>
	/// Battlecry minions (Goldwing, Greedy Partner, Ethereal Augmerchant,
	/// Darkscale Broodmother, Imployee of the Month, Gaslight Gatekeeper, Varden Dawngrasp, Carrier Whelp,
	/// Crow's Nest Lookout, P1CK-P0K3T, Entitled Customer, Spinetail Drake, Shale Spider, Swarthy Swordshiner,
	/// Amber Whelp, Splish-Splash Whelp, Trinket Tracker, Holy Eggbearer, Scarab Keychain, Winterspring Whelp).
	/// </summary>
	internal static class GoldwingMinionsCardsGen
	{
		internal static bool Holding(Controller c, Race race) =>
			c.HandZone.Any(p => p.Card.Type == CardType.MINION && p.Card.IsRace(race));

		/// <summary>Collectible cards of the game's format (the native random pool).</summary>
		internal static IEnumerable<Card> FormatPool(Game g) =>
			(g.FormatType == FormatType.FT_STANDARD ? Cards.AllStandard : Cards.AllWild).Where(Cards.CanGenerate);

		internal static Card RandomCard(Game g, Func<Card, bool> filter)
		{
			Card[] pool = FormatPool(g).Where(filter).ToArray();
			if (pool.Length == 0)
				return null;
			g.OnRandomHappened(true);
			return pool[g.Random.Next(pool.Length)];
		}

		internal static void AddToHand(Controller c, IEntity source, Card card)
		{
			if (card == null || c.HandZone.IsFull)
				return;
			IPlayable entity = Entity.FromCard(c, card);
			entity[GameTag.DISPLAYED_CREATOR] = source.Id;
			Generic.AddHandPhase.Invoke(c, entity);
		}

		internal static void Summon(Game g, Controller c, IEntity source, Card card)
		{
			// a draw trigger (Shenanigans, YOP_017) can turn the drawn minion into a spell
			if (card == null || card.Type != CardType.MINION || c.BoardZone.IsFull)
				return;
			var minion = (Minion)Entity.FromCard(c, card, new EntityData
			{
				{ GameTag.ZONE, (int)Zone.PLAY },
				{ GameTag.DISPLAYED_CREATOR, source.Id }
			});
			Generic.SummonBlock.Invoke(g, minion, -1, source);
		}

		/// <summary>
		/// Discover from the native pool: class cards of the player's class and neutrals (two sets, the engine's usual
		/// discover weighting), or one set of every class when <paramref name="anyClass"/> is set.
		/// </summary>
		internal static ISimpleTask Discover(Func<Card, bool> filter, bool anyClass = false, CardClass only = CardClass.INVALID,
			ISimpleTask afterPick = null) => new CustomTask((g, c, s, t, st) =>
		{
			Card[][] sets;
			if (anyClass)
				sets = new[] { FormatPool(g).Where(filter).ToArray() };
			else if (only != CardClass.INVALID)
				sets = new[] { FormatPool(g).Where(p => Cards.IsClassCard(p, only) && filter(p)).ToArray() };
			else
			{
				CardClass cls = c.HeroClass;
				Card[] all = FormatPool(g).Where(p => Cards.IsClassOrNeutral(p, cls) && filter(p)).ToArray();
				sets = new[] { all.Where(p => !Cards.IsClassCard(p, cls)).ToArray(), all.Where(p => Cards.IsClassCard(p, cls)).ToArray() };
			}
			Card[] choices = DiscoverTask.GetChoices(sets, 3, g.Random);
			if (choices.Length == 0)
				return;
			g.OnRandomHappened(true);
			Generic.CreateChoiceCards.Invoke(c, s, null, ChoiceType.GENERAL, ChoiceAction.HAND, choices, afterPick);
		});

		internal static readonly Dictionary<PlayReq, int> MinionTargetIfAvailable = new Dictionary<PlayReq, int>
		{
			{ PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
		};

		internal static void AddAll(IDictionary<string, CardDef> cards)
		{
			// [NX2_022] Goldwing - Rush. Battlecry: If you're holding a Mech, gain Windfury.
			cards["NX2_022"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (Holding(c, Race.MECHANICAL))
						((Minion)s).HasWindfury = true;
				})
			});

			// [WW_901] Greedy Partner - Battlecry: If you're holding another 2-Cost card, get a Coin.
			cards["WW_901"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (c.HandZone.Any(p => p != s && p.Cost == 2))
						new AddCardTo("GAME_005", EntityType.HAND).Process(g, c, s, t, st);
				})
			});

			// [BT_724] Ethereal Augmerchant - Battlecry: Deal 1 damage to a minion and give it Spell Damage +1.
			cards["BT_724"] = new CardDef(MinionTargetIfAvailable, new Power
			{
				PowerTask = ComplexTask.Create(
					new DamageTask(1, EntityType.TARGET),
					new AddEnchantmentTask("BT_724e", EntityType.TARGET))
			});
			cards["BT_724e"] = new CardDef(new Power { Enchant = new Enchant(GameTag.SPELLPOWER, EffectOperator.ADD, 1) });

			// [CATA_111] Darkscale Broodmother - Battlecry: If you're holding a Dragon, refresh 2 Mana Crystals.
			cards["CATA_111"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (Holding(c, Race.DRAGON))
						c.UsedMana = Math.Max(0, c.UsedMana - 2);
				})
			});

			// [WORK_009] Imployee of the Month - Battlecry: Give a friendly minion Lifesteal.
			cards["WORK_009"] = new CardDef(new Dictionary<PlayReq, int>
			{
				{ PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }
			}, new Power
			{
				PowerTask = new SetGameTagTask(GameTag.LIFESTEAL, 1, EntityType.TARGET)
			});

			// [WW_398] Gaslight Gatekeeper - Battlecry: Shuffle your hand into your deck, then draw that many cards.
			cards["WW_398"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					List<IPlayable> hand = c.HandZone.ToList();
					foreach (IPlayable card in hand)
					{
						c.HandZone.Remove(card);
						Generic.ShuffleIntoDeck.Invoke(c, s, card);
					}
					for (int i = 0; i < hand.Count; i++)
						Generic.Draw(c);
				})
			});

			// [BAR_748] Varden Dawngrasp - Battlecry: Freeze all enemy minions. If any are already Frozen, deal 4 damage to them instead.
			cards["BAR_748"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					foreach (Minion m in c.Opponent.BoardZone.Where(m => !(m is Location)).ToList())
					{
						if (m.IsFrozen)
							Generic.DamageCharFunc.Invoke((IPlayable)s, m, 4, false);
						else
							m.IsFrozen = true;
					}
				})
			});

			// [CATA_556] Carrier Whelp - Battlecry: Get a random Dragon that costs (3) or less.
			cards["CATA_556"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
					AddToHand(c, s, RandomCard(g, p => p.Type == CardType.MINION && p.IsRace(Race.DRAGON) && p.Cost <= 3)))
			});

			// [DED_507] Crow's Nest Lookout - Battlecry: Deal 2 damage to the left and right-most enemy minions.
			// A single enemy minion is both ends and takes 2 twice (replays: DAMAGE 2, then 4).
			cards["DED_507"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					List<Minion> row = c.Opponent.BoardZone.Where(m => !(m is Location)).ToList();
					if (row.Count == 0)
						return;
					foreach (Minion m in new[] { row[0], row[row.Count - 1] })
						Generic.DamageCharFunc.Invoke((IPlayable)s, m, 2, false);
				})
			});

			// [JAIL_456] P1CK-P0K3T - Battlecry: If your deck has 25 or more cards, draw a card.
			cards["JAIL_456"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (c.DeckZone.Count >= 25)
						Generic.Draw(c);
				})
			});

			// [SW_089] Entitled Customer - Battlecry: Deal damage equal to your hand size to all other minions.
			cards["SW_089"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					int n = c.HandZone.Count;
					if (n == 0)
						return;
					foreach (Minion m in c.BoardZone.Concat(c.Opponent.BoardZone)
						         .Where(m => m != s && !(m is Location)).ToList())
						Generic.DamageCharFunc.Invoke((IPlayable)s, m, n, false);
				})
			});

			// [WW_820] Spinetail Drake - Battlecry: If you're holding a Dragon, deal 5 damage to an enemy minion.
			cards["WW_820"] = new CardDef(new Dictionary<PlayReq, int>
			{
				{ PlayReq.REQ_TARGET_IF_AVAILABLE_AND_DRAGON_IN_HAND, 0 }, { PlayReq.REQ_MINION_TARGET, 0 },
				{ PlayReq.REQ_ENEMY_TARGET, 0 }
			}, new Power
			{
				PowerTask = new DamageTask(5, EntityType.TARGET)
			});

			// [DEEP_034] Shale Spider - Battlecry: If you played an Elemental last turn, draw a card.
			cards["DEEP_034"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (c.NumElementalsPlayedLastTurn > 0)
						Generic.Draw(c);
				})
			});

			// [VAC_701] Swarthy Swordshiner - Battlecry: Set the Attack and Durability of your weapon to 3.
			cards["VAC_701"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					Weapon weapon = c.Hero.Weapon;
					if (weapon == null)
						return;
					Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_701e"), (IPlayable)s, weapon);
					weapon[GameTag.DAMAGE] = 0;
					weapon[GameTag.DURABILITY] = 3;
				})
			});
			cards["VAC_701e"] = new CardDef(new Power { Enchant = new Enchant(Effects.SetAttack(3)) });

			// [RLK_915] Amber Whelp - Battlecry: If you're holding a Dragon, deal 3 damage.
			cards["RLK_915"] = new CardDef(new Dictionary<PlayReq, int>
			{
				{ PlayReq.REQ_TARGET_IF_AVAILABLE_AND_DRAGON_IN_HAND, 0 }
			}, new Power
			{
				PowerTask = new DamageTask(3, EntityType.TARGET)
			});

			// [WW_819] Splish-Splash Whelp - Battlecry: If you're holding a Dragon, gain an empty Mana Crystal.
			cards["WW_819"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (Holding(c, Race.DRAGON))
						new ManaCrystalEmptyTask(1).Process(g, c, s, t, st);
				})
			});

			// [NX2_014] Trinket Tracker - Battlecry: Draw a 1-Cost spell. (Replays: no enchantment on the drawn card.)
			cards["NX2_014"] = new CardDef(new Power
			{
				PowerTask = ComplexTask.DrawFromDeck(1, SelfCondition.IsSpell, new SelfCondition(me => me.Cost == 1))
			});

			// [DINO_411] Holy Eggbearer - Battlecry: Draw a 0-Attack minion.
			cards["DINO_411"] = new CardDef(new Power
			{
				PowerTask = ComplexTask.DrawFromDeck(1, SelfCondition.IsMinion,
					new SelfCondition(me => me is Minion m && m.AttackDamage == 0))
			});

			// [TOY_006] Scarab Keychain - Battlecry: Discover a 2-Cost card.
			cards["TOY_006"] = new CardDef(new Power
			{
				PowerTask = Discover(p => p.Cost == 2)
			});

			// [CATA_484] Winterspring Whelp - Battlecry: Discover a 1-Cost spell from any class.
			cards["CATA_484"] = new CardDef(new Power
			{
				PowerTask = Discover(p => p.Type == CardType.SPELL && p.Cost == 1, anyClass: true)
			});
		}
	}
}
