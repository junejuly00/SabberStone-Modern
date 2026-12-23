// SPDX-License-Identifier: AGPL-3.0-or-later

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
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Standard
{
	/// <summary>
	/// cards that change the deck before the game (Prince Renathal, Azalina Soulsever, Commander Beatrix,
	/// King of the Underbelly, E.T.C., Band Manager, Maestra of the Masquerade). The deck itself is built by
	/// <see cref="DeckRules"/>; here are the starting Health, the Battlecries and Maestra's Disguise.
	/// </summary>
	internal static class DeckRuleCardsGen
	{
		/// <summary>
		/// Starting Health 40. Replays: after the mulligan, in the Start of Game window (REV_018e / TLC_835e on the hero),
		/// from the deck or the hand, also for a Renathal copied into Azalina's deck.
		/// </summary>
		private static Trigger StartingHealth40 => new Trigger(TriggerType.START_OF_GAME)
		{
			SingleTask = new CustomTask((g, c, s, t, st) =>
			{
				if (c.Hero.BaseHealth < 40)
					c.Hero.BaseHealth = 40;
			})
		};

		internal static void AddAll(IDictionary<string, CardDef> cards)
		{
			// [REV_018] Prince Renathal - Your deck size and starting Health are 40.
			cards[DeckRules.Renathal] = new CardDef(new Power { Trigger = StartingHealth40 });
			cards["REV_018e"] = new CardDef();

			// [JAIL_430] Azalina Soulsever - Your starting Health is 40. Your deck is 20 cards, plus 20 copied from your
			// enemy. Battlecry: Draw until your hand is full.
			cards[DeckRules.Azalina] = new CardDef(new Power
			{
				Trigger = StartingHealth40,
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					while (!c.HandZone.IsFull && c.DeckZone.Count > 0)
						if (Generic.Draw(c) == null) // nothing is drawn once a hero is dying
							break;
				})
			});
			cards["JAIL_430e1"] = new CardDef();

			// [JAIL_397] Commander Beatrix - Taunt. While building your deck, pick a 2-Cost minion. Ten copies join your deck!
			// Replays: her Start of Game trigger changes nothing visible; the copies are in the deck from the start.
			cards[DeckRules.Beatrix] = new CardDef();

			// [JAIL_831] King of the Underbelly - While building your deck, pick 3 contraband Beasts.
			// Battlecry: Discover one. It costs (3) less.
			cards[DeckRules.King] = new CardDef(new Power { PowerTask = DeckRules.DiscoverFromSideboard(DeckRules.King, 3) });

			// [ETC_080] E.T.C., Band Manager - While building your deck, assemble a band of 3 cards. Battlecry: Discover one!
			cards[DeckRules.Etc] = new CardDef(new Power { PowerTask = DeckRules.DiscoverFromSideboard(DeckRules.Etc, 0) });

			// [SW_050] Maestra of the Masquerade - You start the game as a different class until you play a Rogue card.
			cards[DeckRules.Maestra] = new CardDef();
			// [SW_050e] Disguise - on the player; after a card of the deck's class is played, the own hero comes back.
			cards["SW_050e"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					Condition = new SelfCondition(p => p.Card.Class == p.Controller.BaseClass),
					SingleTask = new CustomTask((g, c, s, t, st) =>
					{
						DeckRules.Unmask(c);
						(s as Enchantment)?.Remove();
					})
				}
			});
		}
	}
}
