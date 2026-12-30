using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Auras;
using SabberStoneCore.CardSets.Standard;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.Model
{
	/// <summary>
	/// Swaps cards that a player cannot see for other cards, so that a copy of a game can be searched without using the
	/// real ones. Nothing here resolves a game event: no card counts as drawn, played, removed or shuffled.
	/// Use it on a <see cref="Game.Clone"/>.
	/// </summary>
	public static class HiddenZones
	{
		private const GameTag SideboardOf = GameTag.TAG_SCRIPT_DATA_NUM_2;
		private const GameTag SpellSchool = GameTag.SPELL_SCHOOL;
		private const int Holy = 5;

		/// <summary>
		/// Replaces a card in a hand, a deck or a secret zone by a new entity with the same id and position. Enchantments
		/// and changed stats of the old card are dropped; auras and triggers that work in that zone are activated.
		/// </summary>
		public static IPlayable Replace(IPlayable old, Card card)
		{
			Controller c = old.Controller;
			Game game = old.Game;
			IZone zone = old.Zone;
			if (!(zone is HandZone || zone is DeckZone || zone is SecretZone secrets && old != secrets.Quest))
				throw new ArgumentException($"{old} is not in a hand, a deck or a secret zone.");
			if (zone is SecretZone && card.Type != CardType.SPELL)
				throw new ArgumentException($"{card} cannot be a secret.");

			Detach(old);
			if (card.ChooseOne)
				foreach (string option in card.ChooseOneOptions)
					Entity.FromCard(c, game.ResolveCard(option),
						new EntityData { [GameTag.CREATOR] = old.Id, [GameTag.PARENT_CARD] = old.Id }, c.SetasideZone);
			var now = (Playable)Entity.FromCard(c, card, new EntityData { [GameTag.ZONE] = (int)zone.Type }, null, old.Id);

			switch (zone)
			{
				case HandZone hand:
					hand.ChangeEntity(old, now);
					now.EnteredHandTurn = ((Playable)old).EnteredHandTurn;
					ActivateInHand(hand, now);
					break;
				case DeckZone deck:
					deck.ChangeEntity(old, now);
					now.Power?.Trigger?.Activate(now, TriggerActivation.DECK);
					break;
				case SecretZone secretZone:
					secretZone.ChangeEntity((Spell)old, (Spell)now);
					now.OrderOfPlay = old.OrderOfPlay;
					now.Power?.Trigger?.Activate(now);
					now.IsExhausted = old.IsExhausted;
					RewriteCast(c, old, now);
					break;
			}
			RewriteOpeningHand(c, old.Id, card);
			return now;
		}

		/// <summary>Puts the deck in the given order; the last id is drawn first.</summary>
		public static void ReorderDeck(Controller c, IReadOnlyList<int> ids)
		{
			Dictionary<int, IPlayable> cards = c.DeckZone.ToDictionary(p => p.Id);
			if (ids.Count != cards.Count || ids.Distinct().Count() != ids.Count || !ids.All(cards.ContainsKey))
				throw new ArgumentException("The ids are not exactly the cards of the deck.");
			c.DeckZone.SetOrder(ids.Select(id => cards[id]).ToArray());
		}

		/// <summary>Rewrites everything the game remembers about the deck the player started with.</summary>
		public static void SetStartingDeck(Controller c, IReadOnlyList<Card> cards)
		{
			c.DeckCards = cards.ToList();
			c.StartedWithoutDuplicates = cards.Select(p => p.Name).Distinct().Count() == cards.Count;
			c.StartingMinionCost = cards.Where(p => p.Type == CardType.MINION).Sum(p => p.Cost);
			c.StartingDeckHasSpells = cards.Any(p => p.Type == CardType.SPELL);
			c.StartingDeckRunes = 0;
			c.StartingStarCraftFactions = 0;
			foreach (Card card in cards)
			{
				c.StartingStarCraftFactions |= StarCraftCardsGen.FactionMask(card);
				if (card[GameTag.COST_BLOOD] > 0) c.StartingDeckRunes |= 1;
				if (card[GameTag.COST_FROST] > 0) c.StartingDeckRunes |= 2;
				if (card[GameTag.COST_UNHOLY] > 0) c.StartingDeckRunes |= 4;
			}
			c.DeckZone.ResetParity(cards.Concat(c.DeckZone.Select(p => p.Card)));
			c.Game.ForgetConfiguredDeck(c);
		}

		/// <summary>The picks of E.T.C. and King of the Underbelly that are still outside the deck, with the rule card's asset id.</summary>
		public static IReadOnlyList<(Card Card, int Rule)> GetSideboard(Controller c) =>
			SideboardEntities(c).Select(p => (p.Card, p[SideboardOf])).ToList();

		public static void SetSideboard(Controller c, IReadOnlyList<(Card Card, int Rule)> cards)
		{
			foreach (IPlayable old in SideboardEntities(c))
			{
				RemoveOptions(old);
				c.SetasideZone.Remove(old);
				c.Game.IdEntityDic.Remove(old.Id);
			}
			foreach ((Card card, int rule) in cards)
			{
				IPlayable entity = Entity.FromCard(c, card);
				entity[SideboardOf] = rule;
				c.SetasideZone.Add(entity);
			}
		}

		/// <summary>True while a Rewind is on offer: the game then holds a snapshot with every real card.</summary>
		public static bool HasPendingRewind(Game game) => game.Rewind != null;

		private static List<IPlayable> SideboardEntities(Controller c)
		{
			int etc = Cards.FromId(Actions.DeckRules.Etc).AssetId, king = Cards.FromId(Actions.DeckRules.King).AssetId;
			return c.SetasideZone.Where(p => p[SideboardOf] == etc || p[SideboardOf] == king).ToList();
		}

		private static void Detach(IPlayable old)
		{
			Game game = old.Game;
			if (old.Zone is HandZone hand)
				foreach (Aura aura in hand.Auras.ToArray())
					aura.DeApply(old);
			old.OngoingEffect?.Remove();
			old.ActivatedTrigger?.Remove();
			if (old.AppliedEnchantments != null)
				foreach (Enchantment enchantment in old.AppliedEnchantments.ToArray())
				{
					enchantment.OngoingEffect?.Remove();
					enchantment.ActivatedTrigger?.Remove();
					game.OneTurnEffectEnchantments.Remove(enchantment);
				}
			game.OneTurnEffects.RemoveAll(p => p.entityId == old.Id);
			RemoveOptions(old);
		}

		private static void RemoveOptions(IPlayable owner)
		{
			if (owner.ChooseOnePlayables == null) return;
			foreach (IPlayable option in owner.ChooseOnePlayables)
			{
				// Copies of a game share the option objects of the original, so look the option up by id.
				IPlayable own = owner.Controller.SetasideZone.FirstOrDefault(p => p.Id == option?.Id);
				if (own == null) continue;
				owner.Controller.SetasideZone.Remove(own);
				owner.Game.IdEntityDic.Remove(own.Id);
			}
		}

		/// <summary>The lasting effects that HandZone.Add switches on, without its events and counters.</summary>
		private static void ActivateInHand(HandZone hand, Playable card)
		{
			IAura aura = card.Power?.Aura;
			if (aura is AdaptiveCostEffect cost)
				cost.Activate(card);
			else if (ZilliaxCardsGen.HasTicking(card.Card))
				ZilliaxCardsGen.TickingDiscount.Activate(card);
			else if (aura is AdaptiveEffect adaptive && adaptive.IsHealthCost)
			{
				adaptive.Activate(card);
				card.OngoingEffect.Update();
			}
			else if (aura is AstralAutomatonCardsGen.DrawnWeaponAttack weaponAttack)
			{
				weaponAttack.Activate(card);
				card.OngoingEffect.Update();
			}
			else if (aura is StickybombSaboteurCardsGen.SabotageAura sabotage)
				sabotage.Activate(card);
			card.Power?.Trigger?.Activate(card, TriggerActivation.HAND);
			foreach (Aura handAura in hand.Auras.ToArray())
				handAura.EntityAdded(card);
		}

		private static void RewriteOpeningHand(Controller c, int id, Card card)
		{
			if (c.OpeningHand.All(p => p.Id != id)) return;
			// StartingHandWithCoin is the same hand in the same order, plus The Coin.
			var withCoin = (Card[])c.StartingHandWithCoin.Clone();
			int next = 0;
			for (int i = 0; i < withCoin.Length; i++)
				if (withCoin[i].Id != "GAME_005" && c.OpeningHand[next++].Id == id)
					withCoin[i] = card;
			c.StartingHandWithCoin = withCoin;
			c.OpeningHand = c.OpeningHand.Select(p => p.Id == id ? (id, card) : p).ToArray();
		}

		/// <summary>The player's records of a cast secret name the card; opponents only saw that a secret was cast.</summary>
		private static void RewriteCast(Controller c, IPlayable old, IPlayable now)
		{
			for (int i = 0; i < c.PlayHistory.Count; i++)
				if (c.PlayHistory[i].SourceId == old.Id)
					c.PlayHistory[i] = new PlayHistoryEntry(c.PlayHistory[i], now.Card);
			Swap(c.CardsPlayedThisTurn, card => true);
			Swap(c.SpellsCastOutsideStartingDeck, card => true);
			Swap(c.SchoolSpellsCast, card => card[SpellSchool] > 0);
			Swap(c.HolySpellsCastThisTurn, card => card[SpellSchool] == Holy);

			void Swap(List<Card> list, Func<Card, bool> belongs)
			{
				int at = list.LastIndexOf(old.Card);
				if (at < 0) return;
				if (belongs(now.Card)) list[at] = now.Card;
				else list.RemoveAt(at);
			}
		}
	}
}
