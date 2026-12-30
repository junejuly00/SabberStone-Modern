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
		private const int Fire = 2, Frost = 3, Holy = 5;
		private const GameTag OtherClassCardsAdded = (GameTag)90932;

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
			game.TransformedBeforePlay.Remove(old.Id);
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

		/// <summary>
		/// The player's records of a cast secret name the card or count its spell school; opponents only saw that a secret
		/// was cast. Takes the old spell out of every record and enters the new one.
		/// </summary>
		private static void RewriteCast(Controller c, IPlayable old, IPlayable now)
		{
			int turn = -1, paid = 0;
			for (int i = 0; i < c.PlayHistory.Count; i++)
				if (c.PlayHistory[i].SourceId == old.Id)
				{
					turn = c.PlayHistory[i].Turn;
					paid = c.PlayHistory[i].SourceCost;
					c.PlayHistory[i] = new PlayHistoryEntry(c.PlayHistory[i], now.Card);
				}
			Rename(c.CardsPlayedThisTurn);
			Rename(c.SpellsCastOutsideStartingDeck);

			c.HolySpellsCastThisTurn.Remove(old.Card);
			// Without a play on record the secret may have been put into the zone without a cast.
			if (c.SchoolSpellsCast.Remove(old.Card)) CountCast(old.Card, -1);
			if (turn >= 0) CountCast(now.Card, 1);

			void Rename(List<Card> list)
			{
				int at = list.LastIndexOf(old.Card);
				if (at >= 0) list[at] = now.Card;
			}

			void CountCast(Card spell, int change)
			{
				int school = spell[SpellSchool];
				if (school <= 0) return;
				if (change > 0) c.SchoolSpellsCast.Add(spell);
				SetBit(LightOfTheNewMoonCardsGen.SpellSchoolsCast, school,
					school <= 7 && c.SchoolSpellsCast.Any(p => p[SpellSchool] == school));
				if (school == Frost) Set(c, ComplexACardsGen.FrostSpellsCast, c[ComplexACardsGen.FrostSpellsCast] + change);
				if (school == Holy)
				{
					c.NumHolySpellsCast += change;
					Set(c, SunkenCardsGen.HolyManaPaid, c[SunkenCardsGen.HolyManaPaid] + change * paid);
					if (change > 0) c.LastHolySpellCastTurn = Math.Max(c.LastHolySpellCastTurn, turn);
					else if (c.LastHolySpellCastTurn == turn)
						c.LastHolySpellCastTurn = c.PlayHistory.Where(p => p.SourceCard[SpellSchool] == Holy)
							.Select(p => p.Turn).DefaultIfEmpty(-1).Max();
					if (change > 0 && turn == c.Game.Turn) c.HolySpellsCastThisTurn.Add(spell);
				}
				if (school == Fire && turn >= 0)
				{
					bool cast = c.PlayHistory.Any(p => p.Turn == turn && p.SourceCard[SpellSchool] == Fire);
					// FireTurns has one bit for each of the last three turns of the player, the latest lowest.
					int turnsEnded = (c.Game.Turn - turn + 1) / 2;
					if (turnsEnded == 0) Set(c, AngstyRhapsodyCardsGen.FireThisTurn, cast ? 1 : 0);
					else if (turnsEnded <= 3) SetBit(AngstyRhapsodyCardsGen.FireTurns, turnsEnded - 1, cast);
				}
			}

			void SetBit(GameTag tag, int bit, bool on) => Set(c, tag, on ? c[tag] | 1 << bit : c[tag] & ~(1 << bit));
		}

		/// <summary>
		/// Recounts what the engine counted about cards entering the hand, from the cards played so far and the present hand.
		/// Call it when the hidden cards are in place.
		/// </summary>
		public static void RecountHandCards(Controller c)
		{
			List<Card> held = c.PlayHistory.Where(p => p.SourceId > 0).GroupBy(p => p.SourceId).Select(p => p.First().SourceCard)
				.Concat(c.HandZone.Select(p => p.Card)).ToList();
			Set(c, OtherClassCardsAdded, held.Count(p => !Cards.IsClassOrNeutral(p, c.HeroClass)));
			Set(c, Controller.NonRogueCardsAdded, held.Count(p => !Cards.IsClassOrNeutral(p, CardClass.ROGUE)));
			c.NativeTags.Remove(TitansClosingCardsGen.LastSpellDrawTurn);
		}

		private static void Set(Controller c, GameTag tag, int value)
		{
			if (value == 0) c.NativeTags.Remove(tag);
			else c[tag] = value;
		}
	}
}
