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

namespace SabberStoneCore.CardSets.Standard
{
	/// <summary>
	/// Draw / deck family (Unseen Atlas, Sir Finley Sea Guide, Feast of Souls,
	/// Pack Mule, Roaring Applause, Knight of Anointment, Eat! The! Imp!, Triple Sevens, Radar Detector, Costumed Singer,
	/// Fae Trickster, Gift of the Naaru, Conflagrate, Sigils of Alacrity and Time).
	/// </summary>
	internal static class TheUnseenAtlasDrawCardsGen
	{
		/// <summary>SPELL_SCHOOL values of build 251952 (Blizzard enum).</summary>
		internal const int HolySpellSchool = 5;
		internal const int ShadowSpellSchool = 6;

		internal static SelfCondition IsSpellSchool(int school) =>
			new SelfCondition(me => me is Spell && me.Card[GameTag.SPELL_SCHOOL] == school);

		internal static int MinionTypes(Controller c)
		{
			int count = 0;
			foreach (Race race in Enum.GetValues(typeof(Race)))
			{
				if (race == Race.INVALID || race == Race.ALL)
					continue;
				if (c.BoardZone.Any(m => !(m is Location) && m.IsRace(race)))
					count++;
			}
			return count;
		}

		private static readonly Dictionary<PlayReq, int> FriendlyMinionTarget = new Dictionary<PlayReq, int>
		{
			{ PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }
		};

		private static readonly Dictionary<PlayReq, int> MinionTarget = new Dictionary<PlayReq, int>
		{
			{ PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
		};

		internal static void AddAll(IDictionary<string, CardDef> cards)
		{
			// [JAIL_514] The Unseen Atlas - Draw 3 cards. Costs (1) less for each card in your hand.
			// Replays (16 casts): cost = 10 - hand size including the Atlas itself.
			cards["JAIL_514"] = new CardDef(new Power
			{
				PowerTask = new DrawTask(3),
				Aura = new AdaptiveCostEffect(p => p.Controller.HandZone.Count)
			});

			// [TSC_908] Sir Finley, Sea Guide - Battlecry: Swap your hand with the bottom of your deck.
			// The cards move between zones; nothing is "drawn" (no draw triggers, no Casts When Drawn).
			cards["TSC_908"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					List<IPlayable> hand = c.HandZone.ToList();
					List<IPlayable> bottom = c.DeckZone.Take(hand.Count).ToList();
					foreach (IPlayable card in hand)
						c.HandZone.Remove(card);
					foreach (IPlayable card in bottom)
					{
						IPlayable swapped = c.DeckZone.Remove(card);
						// Hand-entry triggers (BE_997) can refill the hand mid-swap;
						// The surplus burns instead of throwing ZoneException (Regression: ).
						if (c.HandZone.IsFull)
							c.GraveyardZone.Add(swapped);
						else
							c.HandZone.Add(swapped);
					}
					foreach (IPlayable card in hand)
						c.DeckZone.Add(card, 0);
				})
			});

			// [BT_427] Feast of Souls - Draw a card for each friendly minion that died this turn.
			cards["BT_427"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					int n = c.NumFriendlyMinionsThatDiedThisTurn;
					for (int i = 0; i < n; i++)
						Generic.Draw(c);
				})
			});

			// [SW_306] Encumbered Pack Mule - Taunt. When you draw this, add a copy of it to your hand.
			cards["SW_306"] = new CardDef(new Power
			{
				TopdeckTask = new CopyTask(EntityType.SOURCE, Zone.HAND)
			});

			// [ETC_372] Roaring Applause - Draw a card. Repeat for each minion of a different type you control.
			cards["ETC_372"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					int n = 1 + MinionTypes(c);
					for (int i = 0; i < n; i++)
						Generic.Draw(c);
				})
			});

			// [BAR_873] Knight of Anointment - Battlecry: Draw a Holy spell.
			cards["BAR_873"] = new CardDef(new Power
			{
				PowerTask = ComplexTask.DrawFromDeck(1, SelfCondition.IsSpell, IsSpellSchool(HolySpellSchool))
			});

			// [VAC_939] Eat! The! Imp! - Destroy a friendly minion to draw 3 cards.
			// Replays: the DEATHS block (and its Deathrattle) resolves inside the spell, before the draws.
			cards["VAC_939"] = new CardDef(FriendlyMinionTarget, new Power
			{
				PowerTask = ComplexTask.Create(new DestroyTask(EntityType.TARGET, true), new DrawTask(3))
			});

			// [WW_410] Triple Sevens - Deal $7 damage to a minion. Draw 7 cards.
			cards["WW_410"] = new CardDef(MinionTarget, new Power
			{
				PowerTask = ComplexTask.Create(new DamageTask(7, EntityType.TARGET, true), new DrawTask(7))
			});

			// [TSC_079] Radar Detector - Scan the bottom 5 cards of your deck. Draw any Mechs found this way, then shuffle your deck.
			cards["TSC_079"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					List<IPlayable> mechs = c.DeckZone.Take(5)
						.Where(p => p is Minion m && m.IsRace(Race.MECHANICAL)).ToList();
					foreach (IPlayable mech in mechs)
						if (mech.Zone == c.DeckZone)
							Generic.Draw(c, mech);
					c.DeckZone.Shuffle();
				})
			});

			// [JAM_001] Costumed Singer - At the end of your turn, draw a Secret.
			cards["JAM_001"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_END)
				{
					SingleTask = ComplexTask.DrawFromDeck(1, SelfCondition.IsSecret)
				}
			});

			// [EDR_571] Fae Trickster - Deathrattle: Draw a spell that costs (5) or more.
			cards["EDR_571"] = new CardDef(new Power
			{
				DeathrattleTask = ComplexTask.DrawFromDeck(1, SelfCondition.IsSpell, new SelfCondition(me => me.Cost >= 5))
			});

			// [AV_330] Gift of the Naaru - Restore #3 Health to all characters. If any are still damaged, draw a card.
			cards["AV_330"] = new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(
					new HealTask(3, EntityType.ALL),
					new CustomTask((g, c, s, t, st) =>
					{
						bool damaged = new[] { c, c.Opponent }.Any(p =>
							p.Hero.Damage > 0 || p.BoardZone.Any(m => !(m is Location) && m.Damage > 0));
						if (damaged)
							Generic.Draw(c);
					}))
			});

			// [FIR_954] Conflagrate - Deal $5 damage to a minion. Its owner draws a card.
			cards["FIR_954"] = new CardDef(MinionTarget, new Power
			{
				PowerTask = ComplexTask.Create(
					new DamageTask(5, EntityType.TARGET, true),
					new CustomTask((g, c, s, t, st) =>
					{
						if (t != null)
							Generic.Draw(t.Controller);
					}))
			});

			// Sigils: the server triggers the Sigil card itself (TriggerKeyword=SIGIL). A spell's own Trigger is activated
			// on cast (CastSpell) and stays with it; TURN_START triggers run before the turn's draw (Sigils first).
			// [SW_041] Sigil of Alacrity - At the start of your next turn, draw a card and reduce its Cost by (1).
			cards["SW_041"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_START)
				{
					SingleTask = ComplexTask.Create(
						new DrawTask(true),
						new AddEnchantmentTask("SW_041e2", EntityType.STACK)),
					RemoveAfterTriggered = true
				}
			});
			cards["SW_041e2"] = new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(1)) });

			// [YOG_401] Sigil of Time - At the start of your next turn, draw 3 additional cards.
			cards["YOG_401"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_START)
				{
					SingleTask = new DrawTask(3),
					RemoveAfterTriggered = true
				}
			});
		}
	}
}
