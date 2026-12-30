#region copyright
// SabberStone, Hearthstone Simulator in C# .NET Core
// Copyright (C) 2017-2019 SabberStone Team, darkfriend77 & rnilva
//
// SabberStone is free software: you can redistribute it and/or modify
// it under the terms of the GNU Affero General Public License as
// published by the Free Software Foundation, either version 3 of the
// License.
// SabberStone is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU Affero General Public License for more details.
#endregion
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Model;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks.PlayerTasks;

namespace SabberStoneCore.Actions
{
	/// <summary>
	/// Container of game logic functionality, which is invoked by processing a selected option
	/// through <see cref="Game.Process(PlayerTask)"/>.
	/// </summary>
	public static partial class Generic
#pragma warning disable CS1591 // Missing XML comment for publicly visible type or member
	{
		public static int SpellDamageAmount(Spell spell, int amount)
		{
			int owloniusMultiplier = 1;
			foreach (Minion minion in spell.Controller.BoardZone)
				if (minion.Card.Id == "TOY_807" && !minion.IsSilenced && !minion.ToBeDestroyed && !minion.Untouchable)
					owloniusMultiplier *= 2;
			int schoolBonus = CardSets.Standard.SpaceCardsGen.FireSpellDamage(spell)
				+ CardSets.Standard.SpecialCardsGen.FireSpellDamage(spell)
				+ CardSets.Standard.StormwindHooksCardsGen.FireSpellDamage(spell)
				+ CardSets.Standard.BrukanCardsGen.NatureSpellDamage(spell);
			int boardSpellDamage = spell.Controller.CurrentSpellPower + schoolBonus;
			int ownSpellDamage = spell[CardSets.Standard.EmeraldDreamMechanics.OwnSpellDamage];
			amount += owloniusMultiplier * ((spell.ReceveivesDoubleSpellDamage ? 2 : 1) * boardSpellDamage + ownSpellDamage);
			int doubling = CardSets.Standard.CataclysmMechanics.SpellDoubling(spell.Controller);
			if (doubling > 0)
				amount *= (int)Math.Pow(2, doubling);
			return amount;
		}

		public static Func<IPlayable, ICharacter, int, bool, int> DamageCharFunc
			=> (source, target, amount, applySpellDmg) => DamageChar(source, target, amount, applySpellDmg, false);

		internal static int DamageChar(IPlayable source, ICharacter target, int amount, bool applySpellDmg, bool deferLifesteal)
			{
				if (applySpellDmg && source is Spell spell)
				{
					amount = SpellDamageAmount(spell, amount);
				}
				else if (source is HeroPower)
				{
					// TODO: Consider this part only when TGT or Rumble is loaded
					amount += source.Controller.Hero.HeroPowerDamage + source.Controller[GameTag.HEROPOWER_DAMAGE];
					if (source.Controller.ControllerAuraEffects[GameTag.HERO_POWER_DOUBLE] > 0)
						amount *= (int)Math.Pow(2, source.Controller.ControllerAuraEffects[GameTag.HERO_POWER_DOUBLE]);
				}
				return ((Character)target).TakeDamage(source, amount, deferLifesteal);
			}

		internal static void ApplyLifesteal(IPlayable source, int amount)
		{
			Game game = source.Controller.Game;
			if (game.History)
				game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, source.Id, source.Card.Id, -1, 0));
			game.Log(LogLevel.VERBOSE, BlockType.ATTACK, "TakeDamage", !game.Logging ? "" : $"lifesteal source {source} has damaged target for {amount}.");
			Hero hero = source.Controller.Hero;
			if (CardSets.Standard.ArmorCostMechanics.IsBothPlayersLifesteal(source))
				source.Controller.Opponent.Hero.TakeHeal(source, amount);
			// Lifesteal resolves before the death phase clears the board.
			Minion converter = source.Controller.BoardZone.FirstOrDefault(m =>
				m.Card.Id == "DMF_230" && !m.IsSilenced && !m.Untouchable);
			if (converter != null)
				source.Controller.Opponent.Hero.TakeDamage(converter, amount, deferLifesteal: true);
			else
				hero.TakeHeal(source, amount);
			if (game.History) game.PowerHistory.Add(new PowerHistoryBlockEnd());
			if (hero.ToBeDestroyed && hero.Health > 0) hero.ToBeDestroyed = false;
		}

		public static Func<Controller, int, bool> AddTempMana
			=> delegate (Controller c, int amount)
			{
				// Temporary Mana is uncapped. Two Coins at ten Mana give twelve Mana.
				c.TemporaryMana += amount;
				return true;
			};

		public static Func<Controller, int, bool, bool> ChangeManaCrystal
			=> delegate (Controller c, int amount, bool fill)
			{
				int baseMana = c.BaseMana;
				int total = baseMana + amount;
				// Ysera raises MAXRESOURCES above 10 (the tag is 10 by default)
				int max = Math.Max(Controller.MaxResources, c[GameTag.MAXRESOURCES]);
				if (total > max)
				{
					c.Game.Log(LogLevel.INFO, BlockType.PLAY, "ChangeManaCrystal", !c.Game.Logging ? "" : $"{c.Name} is already capped in {max} mana crystals.");
					if (!fill)
						c.UsedMana += max - c.BaseMana;
					c.BaseMana = max;

				}
				else if (total < 0)
				{
					c.Game.Log(LogLevel.INFO, BlockType.PLAY, "ChangeManaCrystal", !c.Game.Logging ? "" : $"{c.Name} is back to minimum of 0 mana crystals.");
					c.BaseMana = 0;
				}
				else
				{
					c.BaseMana = total;
					if (!fill)
						c.UsedMana += amount;
				}

				return true;
			};

		public static Func<Controller, Minion, bool> ReturnToHandBlock
			=> delegate (Controller c, Minion minion)
			{
				// A redirected spell can resolve on a minion controlled by the other player.
				c = minion.Controller;
				bool returnedFromBoard = minion.Zone?.Type == Zone.PLAY;
				if (!RemoveFromZone.Invoke(c, minion))
					return false;

				// reset minion
				minion.Reset();

				c.Game.Log(LogLevel.INFO, BlockType.PLAY, "ReturnToHandBlock", !c.Game.Logging ? "" : $"{c.Name} gets {minion} returned.");

				if (!AddHandPhase.Invoke(c, minion))
					return false;

				if (returnedFromBoard)
					CardSets.Standard.BattleOfTheBandsCardsGen.OnReturnedToHand(minion);
				return true;
			};

		public static Func<Controller, IPlayable, bool> RemoveFromZone
			=> delegate (Controller c, IPlayable playable)
			{
				playable.Zone.Remove(playable);
				return true;
			};

		public static Func<Controller, IPlayable, bool> AddHandPhase
			=> delegate (Controller c, IPlayable playable)
			{
				if (c.HandZone.IsFull)
				{
					c.Game.Log(LogLevel.INFO, BlockType.PLAY, "AddHandPhase", !c.Game.Logging ? "" : $"Hand ist full. Card {playable} drawn is burnt to graveyard.");
					c.GraveyardZone.Add(playable);
					return false;
				}

				// add draw block show entity 
				if (c.Game.History && playable != null)
					c.Game.PowerHistory.Add(PowerHistoryBuilder.ShowEntity(playable));

				c.Game.Log(LogLevel.INFO, BlockType.PLAY, "AddHandPhase", !c.Game.Logging ? "" : $"adding to hand {playable}.");
				c.HandZone.Add(playable);
				CardSets.Standard.ThirdCardsGen.MixOnAdd(c, playable);
				CardSets.Standard.SpecialCardsGen.RemixOnAdd(playable);

				return true;
			};

		public static Func<Controller, IPlayable, bool> DiscardBlock
			=> delegate (Controller c, IPlayable playable)
			{
				c.Game.TaskQueue.StartEvent();
				c.Game.TriggerManager.OnDiscardTrigger(playable);
				IPlayable discard = c.HandZone.Remove(playable);
				c.Game.Log(LogLevel.INFO, BlockType.PLAY, "DiscardBlock", !c.Game.Logging ? "" : $"{discard} is beeing discarded.");
				c.GraveyardZone.Add(discard);

				c.DiscardedEntities.Add(discard.Id);
				c.LastCardDiscarded = discard.Id;
				c.Game.ProcessTasks();
				c.Game.TaskQueue.EndEvent();
				return true;
			};

		public static Func<Controller, CardType, IPlayable> JoustBlock
			=> delegate (Controller c, CardType type)
			{
				IPlayable card, cardOp;
				{
					var rnd = c.Game.Random;
					var span = c.DeckZone.GetSpan();
					Span<int> buffer = stackalloc int[Math.Max(c.DeckZone.Count, c.Opponent.DeckZone.Count)];
					int k = 0;
					for (int i = 0; i < span.Length; i++)
					{
						if (span[i].Card.Type != type) continue;
						buffer[k++] = i;
					}
					card = k == 0 ? null : span[rnd.Next(k)];

					span = c.Opponent.DeckZone.GetSpan();
					k = 0;
					for (int i = 0; i < span.Length; i++)
					{
						if (span[i].Card.Type != type) continue;
						buffer[k++] = i;
					}
					cardOp = k == 0 ? null : span[rnd.Next(k)];
				}

				if (c.Game.History)
				{
					// TODO: should create new entities?

					var info = new List<int>();
					if (card != null)
					{
						info.Add(card.Id);
						card[GameTag.REVEALED] = 1;
					}
					if (cardOp != null)
					{
						info.Add(cardOp.Id);
						cardOp[GameTag.REVEALED] = 1;
					}
					if (card != null)
						c.Game.PowerHistory.Add(PowerHistoryBuilder.FullEntity(card));
					if (cardOp != null)
						c.Game.PowerHistory.Add(PowerHistoryBuilder.FullEntity(cardOp));
					if (card != null)
						c.Game.PowerHistory.Add(PowerHistoryBuilder.ShowEntity(card));
					if (cardOp != null)
						c.Game.PowerHistory.Add(PowerHistoryBuilder.ShowEntity(cardOp));
					var metaData = new PowerHistoryMetaData()
					{
						Type = MetaDataType.JOUST,

						Info = info
					};
					c.Game.PowerHistory.Add(metaData);
					if (card != null)
					{
						c.Game.PowerHistory.Add(PowerHistoryBuilder.HideEntity(card));
						card[GameTag.REVEALED] = 0;
					}
					if (cardOp != null)
					{
						c.Game.PowerHistory.Add(PowerHistoryBuilder.HideEntity(cardOp));
						cardOp[GameTag.REVEALED] = 0;
					}

					// if new entities are created, must be moved to setaside
				}

				bool success = (card?.Cost ?? -1) > (cardOp?.Cost ?? -1);
				c.Game.Log(LogLevel.INFO, BlockType.JOUST, "JoustBlock", !c.Game.Logging ? "" : $"{c.Name} initiatets joust with {card} {card?.Cost} vs. {cardOp?.Cost} {cardOp}, {(success ? "Won" : "Loose")} the joust.");

				// TODO shuffle deck .... or ... just let it be?
				return success ? card : null;
			};

		public static Func<Controller, IEntity, IPlayable, bool> ShuffleIntoDeck
			=> delegate (Controller c, IEntity sender, IPlayable playable)
			{
				if (c.DeckZone.IsFull)
				{
					c.Game.Log(LogLevel.INFO, BlockType.PLAY, "ShuffleIntoDeck",
						!c.Game.Logging ? "" : "Can't add a card to full deck.");
					return false;
				}

				c.Game.Log(LogLevel.INFO, BlockType.PLAY, "ShuffleIntoDeck", !c.Game.Logging ? "" : $"adding to deck {playable}.");

				// don't activate powers when shuffling cards back into the deck
				//c.DeckZone.Add(playable, c.DeckZone.Count == 0 ? -1 : Util.Random.Next(c.DeckZone.Count + 1));
				c.DeckZone.AddAtRandomPosition(playable);
				IEntity shuffleSource = sender ?? c.Game.TaskQueue.CurrentSource;
				bool shuffleAction = shuffleSource?.Controller == c && c.Game.TaskQueue.FirstShuffleInTask(c);
				if (shuffleAction)
					c[CardSets.Standard.UnderbrushTrackerCardsGen.ShuffleActions]++;

				// Chained Guardian counts every plague card that actually enters its opponent's deck.
				// The count is kept on the receiving controller, so its opponent can read it from the aura.
				if (playable.Card.Id == "TTN_450t" || playable.Card.Id == "TTN_450t2" || playable.Card.Id == "TTN_450t3")
					c[(GameTag)90937]++;

				if (shuffleSource is IPlayable p && c.Game.TriggerManager.HasShuffleIntoDeckTrigger)
				{
					EventMetaData temp = c.Game.CurrentEventData;

					c.Game.CurrentEventData = new EventMetaData(p, playable, shuffleAction ? 1 : 0);

					c.Game.TriggerManager.OnShuffleIntoDeckTrigger(playable);

					c.Game.CurrentEventData = temp;
				}

				// add hide entity 
				if (c.Game.History)
					c.Game.PowerHistory.Add(PowerHistoryBuilder.HideEntity(playable));

				return true;
			};

		public static Func<Controller, Card, Minion, bool> TransformBlock
			=> delegate (Controller c, Card card, Minion oldMinion)
			{
				if (oldMinion.Zone?.Type != Zone.PLAY)
					return false;

				if (TryReplaceTransformation(oldMinion, card))
					return true;

				if (!(Entity.FromCard(c, card) is Minion newMinion))
				{
					c.Game.Log(LogLevel.WARNING, BlockType.PLAY, "TransformBlock", !c.Game.Logging ? "" : $"missing final tranformation.");
					return false;
				}

				//oldMinion[GameTag.LINKED_ENTITY] = newMinion.Id;
				//newMinion[GameTag.LINKED_ENTITY] = oldMinion.Id;
				if (c.Game.CurrentEventData?.EventSource == oldMinion)
					c.Game.CurrentEventData.EventSource = newMinion;

				c.BoardZone.Replace(oldMinion, newMinion);

				c.Game.Log(LogLevel.INFO, BlockType.PLAY, "TransformBlock", !c.Game.Logging ? "" : $"{oldMinion} got transformed into {newMinion}.");
				return true;
			};

		private static bool TryReplaceTransformation(Minion original, Card replacement)
		{
			if (original.Card.Id != "REV_925" || original.IsSilenced || replacement.Type != CardType.MINION ||
			    original.Zone != original.Controller.BoardZone)
				return false;

			Controller owner = original.Controller;
			if (!owner.BoardZone.IsFull)
			{
				var summoned = (Minion)Entity.FromCard(owner, replacement);
				SummonBlock.Invoke(owner.Game, summoned, original.ZonePosition + 1, original);
			}
			return true;
		}

		/// <summary>
		/// Creates a new <see cref="Enchantment"/> and attaches it to the given target.
		/// </summary>
		/// <param name="g">The game context.</param>
		/// <param name="enchantmentCard">The base Card for the enchantment.</param>
		/// <param name="creator">The creator entity.</param>
		/// <param name="target">The target entity.</param>
		/// <param name="num1">ScriptTag1</param>
		/// <param name="num2">ScriptTag2</param>
		/// <param name="entityId">The entity ID to be stored in the enchantment. (e.g. carnivorous Cube)</param>
		public static void AddEnchantmentBlock(in Game g, in Card enchantmentCard, in IPlayable creator, IEntity target, int num1 = -1, int num2 = -1, int entityId = 0)
		{
			Power power = enchantmentCard.Power;
			if (enchantmentCard.Id == "RLK_822e2")
			{
				Enchantment.GetInstance(creator.Controller, in creator, in target, in enchantmentCard);
				return;
			}

			// A Paladin Aura marked by Gelbin's Triumph lasts one additional turn per marker.
		if (num1 > 0 && target is Controller && creator is Spell && creator[(GameTag)101003] > 0)
			num1 += creator[(GameTag)101003];

			if (power.Enchant is OngoingEnchant &&
			    target is IPlayable entity &&
			    entity.OngoingEffect is OngoingEnchant ongoingEnchant)
			{	// Increment the count of existing OngoingEnchant
				ongoingEnchant.Count++;
				return;
			}

			if (g.History || power.Aura != null || power.Trigger != null || power.DeathrattleTask != null || enchantmentCard.Modular ||
			    enchantmentCard.Id == "MAW_021e" || enchantmentCard.Id == "GDB_304e" || enchantmentCard.Id == "TTN_079e" ||
			    enchantmentCard.Id == "CATA_493e") // Duke counts existing bonuses on each zone entry.
			{	// Create Enchantment instance Only when it is needed.
				// As an owner entity for Auras, Triggers or Deathrattle tasks.
				// We also maintain Modular (Magnetic) Enchantments for Kangor's Endless Army.
				Enchantment enchantment = Enchantment.GetInstance(creator.Controller, in creator, in target, in enchantmentCard, num1, num2);
				CardSets.Standard.ObjectiveMechanics.Link(creator, target, enchantment, num1);

				power.Aura?.Activate(enchantment);
				power.Trigger?.Activate(enchantment);

				if (power.Enchant?.RemoveWhenPlayed ?? false)
					Enchant.RemoveWhenPlayedTrigger.Activate(enchantment);

				if (entityId > 0)
				{
					enchantment.CapturedCard = g.IdEntityDic[entityId].Card;
					if (g.Logging)
						g.Log(LogLevel.DEBUG, BlockType.POWER,
							"AddEnchantmentBlock", $"{g.IdEntityDic[entityId]} is captured in {enchantment}.");
				}
			}

			//	no indicator enchantment entities when History option is off
			if (target is Minion gainer && power.Enchant != null)
			{
				// "after this gains stats" (Dalaran Champion, Wickerfang's Legs).
				int atk = gainer[GameTag.ATK], health = gainer[GameTag.HEALTH];
				power.Enchant.ActivateTo(target, num1, num2);
				CardSets.Standard.ColossalCardsGen.OnStatsGained(g, creator, gainer,
					gainer[GameTag.ATK] - atk, gainer[GameTag.HEALTH] - health);
				return;
			}
			power.Enchant?.ActivateTo(target, num1, num2);
		}

		public static Func<Controller, IPlayable, Card, bool, IPlayable> ChangeEntityBlock { get; } = ChangeEntity(false);
		internal static Func<Controller, IPlayable, Card, bool, IPlayable> ChangeEntityKeepingCost { get; } = ChangeEntity(true);

		private static Func<Controller, IPlayable, Card, bool, IPlayable> ChangeEntity(bool keepBaseCost)
			=> delegate (Controller c, IPlayable p, Card newCard, bool removeEnchantments)
			{
				// EDR_529 Plucky Podling: it transforms into a minion that costs (2) more.
				newCard = CardSets.Standard.DeckHandAndBoardCardsGen.PodlingTarget(c.Game, p, newCard);
				if (p is Minion original && TryReplaceTransformation(original, newCard))
					return p;
				newCard = CardSets.Standard.TransferStudentCardsGen.OnBoard(c.Game, newCard);
				if (!c.Game.Player1.PlayHistory.Concat(c.Game.Player2.PlayHistory).Any(e => e.SourceId == p.Id))
					c.Game.TransformedBeforePlay.Add(p.Id);
				bool changedWhirlwind = p.Card.Id == "DAL_742" && p.Zone == c.BoardZone;

				c.Game.Log(LogLevel.VERBOSE, BlockType.TRIGGER, "ChangeEntityBlock",
					!c.Game.Logging ? "" : $"{p} is changed into {newCard}.");

				//if (!(p.Zone is HandZone hand))
				//	throw new InvalidOperationException($"{p} is not in Hand. ({p.Zone})");

				if (removeEnchantments)
				{
					CardSets.Standard.AngstyRhapsodyCardsGen.ClearTrainingMark(p);
					// 12.0 Game Mechanics Update: Clear all applied enchantments when shifting
					if (p.AppliedEnchantments != null)
						for (int i = p.AppliedEnchantments.Count - 1; i >= 0; i--)
							p.AppliedEnchantments[i].Remove();

					if (p is Minion m)
					{
						m.ResetAttributes();
						m.NativeTags.Remove(GameTag.SPELLPOWER);
						// What the old minion stored (Nagaling's spell) means nothing to the new one.
						if (m.Zone is BoardZone)
						{
							m.NativeTags.Remove(GameTag.TAG_SCRIPT_DATA_NUM_1);
							m.NativeTags.Remove(GameTag.TAG_SCRIPT_DATA_NUM_2);
						}
					}
				}

				p.ActivatedTrigger?.Remove();
				p.OngoingEffect?.Remove();

				HandZone hand = p.Zone as HandZone;
				BoardZone board = p.Zone as BoardZone;
				int id = p.Id;

				// Detach the target from Auras
				if (hand != null)
					hand.Auras.ForEach(a => a.DeApply(p));
				else if
					(board != null)
				{
					board.Auras.ForEach(a => a.DeApply(p));

					if (p.Card.Untouchable)
					{
						board.DecrementUntouchablesCount();
					}
				}

				// Detaching a hand aura can read and cache the old card's cost.
				if (removeEnchantments)
					((Playable) p).ResetCost();

				if (p.Card.Type == newCard.Type)
				{
					if (c.Game.History)
					{
						EntityData differTags = new EntityData();
						Dictionary<GameTag, int> newTags = newCard.Tags;
						foreach (KeyValuePair<GameTag, int> item in p.Card.Tags)
							differTags.Add(item.Key,
								newTags.TryGetValue(item.Key, out int value)
									? value
									: 0);
						foreach (KeyValuePair<GameTag, int> item in newTags)
							if (!differTags.ContainsKey(item.Key))
								differTags.Add(item);

						c.Game.PowerHistory.Add(new PowerHistoryChangeEntity()
						{
							CardId = newCard.Id,
							Entity = new PowerHistoryEntity()
							{
								Id = p.Id,
								Name = "",
								Tags = differTags
							}
						});
					}


					Playable pp = (Playable)p;
					int oldCost = p.Card.Cost;
					p.Card = newCard;
					if (keepBaseCost)
					{
						pp._modifiedCost = pp._modifiedCost ?? oldCost;
						pp._costManager?.QueueUpdate();
					}
					else if (pp._costManager != null)
						pp._modifiedCost = pp._costManager.EntityChanged(newCard.Cost);
					else
						// A cost read caches the printed price. Retain any discount, even below zero.
						pp._modifiedCost += newCard.Cost - oldCost;
				}
				else
				{
					Playable entity;
					switch (newCard.Type)
					{
						case CardType.MINION:
							entity = new Minion(c, newCard, p.NativeTags, id);
							break;
						case CardType.SPELL:
							entity = new Spell(c, newCard, p.NativeTags, id);
							break;
						case CardType.HERO:
							entity = new Hero(c, newCard, p.NativeTags, id);
							break;
						case CardType.WEAPON:
							entity = new Weapon(c, newCard, p.NativeTags, id);
							break;
						case CardType.LOCATION:
							entity = new Location(c, newCard, p.NativeTags, id);
							break;
						default:
							throw new ArgumentNullException();
					}

					if (c.Game.History)
					{
						EntityData differTags = new EntityData();
						Dictionary<GameTag, int> newTags = newCard.Tags;
						foreach (KeyValuePair<GameTag, int> item in c.Card.Tags)
							differTags.Add(item.Key,
								newTags.TryGetValue(item.Key, out int value)
									? value
									: 0);
						foreach (KeyValuePair<GameTag, int> item in newTags)
							if (!differTags.ContainsKey(item.Key))
								differTags.Add(item);

						c.Game.PowerHistory.Add(new PowerHistoryChangeEntity()
						{
							CardId = newCard.Id,
							Entity = new PowerHistoryEntity()
							{
								Id = p.Id,
								Name = "",
								Tags = differTags
							}
						});
					}

					if (hand != null)
						hand.ChangeEntity(p, entity);
					else if
						(board != null)
						board.ChangeEntity((Minion)p, (Minion)entity);
					else if (p.Zone is DeckZone deck)
						deck.ChangeEntity(p, entity);
					else if (p.Zone is UnlimitedZone unlimited)
						unlimited.ChangeEntity(p, entity);

					c.Game.IdEntityDic[id] = entity;

					Playable pp = (Playable)p;
					if (pp._costManager != null)
						entity._modifiedCost = pp._costManager.EntityChanged(newCard.Cost);
					entity._costManager = pp._costManager;
					p = entity;
				}

				if (newCard.ChooseOne)
				{
					EntityData tags = null;
					if (c.Game.History)
					{
						tags = new EntityData
						{
							{GameTag.CREATOR, id},
							{GameTag.PARENT_CARD, id}
						};
					}

					string[] choices = newCard.ChooseOneOptions;
					p.ChooseOnePlayables = new IPlayable[choices.Length];
					for (int choice = 0; choice < choices.Length; choice++)
						p.ChooseOnePlayables[choice] = Entity.FromCard(c, c.Game.ResolveCard(choices[choice]), tags, c.SetasideZone);
				}

				//switch (p.Zone.Type)
				//{
				//	case Zone.HAND:
				//		p.Power?.Trigger?.Activate(p, TriggerActivation.HAND);
				//		if (p.Power?.Aura is AdaptiveCostEffect e)
				//			e.Activate((Playable)p);
				//		break;
				//	case Zone.DECK:
				//		p.Power?.Trigger?.Activate(p, TriggerActivation.DECK);
				//		break;
				//	case Zone.PLAY:
				//		BoardZone.ActivateAura((Minion) p);
				//		break;
				//}


				// Reapply auras
				if (hand != null)
				{
					p.Power?.Trigger?.Activate(p, TriggerActivation.HAND);
					if (p.Power?.Aura is AdaptiveCostEffect e)
						e.Activate((Playable) p);
					hand.Auras.ForEach(a => a.EntityAdded(p));
				}
				else if (board != null)
				{
					Minion m = (Minion)p;
					if (m.Controller == c.Game.CurrentPlayer)
					{
						if (!m.HasCharge)
						{
							if (m.IsRush)
							{
								m.IsExhausted = false;
								m.AttackableByRush = true;
								c.Game.RushMinions.Add(m.Id);
							}
							else
								m.IsExhausted = true;
						}
						else
							m.IsExhausted = false;
					}
					else
						m.IsExhausted = true;
					BoardZone.ActivateAura(m);
					board.Auras.ForEach(a => a.EntityAdded(p));
					board.AdjacentAuras.ForEach(a => a.BoardChanged = true);
					board.SpawnColossalAppendages(m);
				}
				else if (p.Zone?.Type == Zone.DECK)
				{
					p.Power?.Trigger?.Activate(p, TriggerActivation.DECK);
				}

				if (changedWhirlwind) TitanMechanics.RefreshWhirlwindExhaustion(c);

				// Not sure C'Thun from Shifter Zerus will have Proxy's buffs

				return p;
			};

		public static void OverloadBlock(Controller controller, IPlayable source, bool history)
		{
			// Guidance applies Overload only when the player chooses both offered spells.
			if (source.Card.Id == "YOP_024") return;
			if (!source.Card.HasOverload)
				return;

			if (source is Spell s && s.IsCountered)
				return;

			ApplyOverload(controller, source, source.Card.Overload, history);
		}

		internal static void ApplyOverload(Controller controller, IPlayable source, int amount, bool history)
		{
			if (history)
				controller.Game.PowerHistory.Add(
					PowerHistoryBuilder.BlockStart(BlockType.POWER, source.Id, "", 1, 0));

			controller.OverloadOwed += amount;
			controller.OverloadThisGame += amount;
			controller.Game.TriggerManager.OnOverloadTrigger(source, amount);

			if (history)
				controller.Game.PowerHistory.Add(
					PowerHistoryBuilder.BlockEnd());
		}

		// Work in progress
		public static void RevealCardBlock(IPlayable source, IPlayable target)
		{
			Game game = source.Game;
			if (!game.History) return;

			game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.REVEAL_CARD, source.Id, "", 0, target.Id));
			target.NativeTags[GameTag.REVEALED] = 1;
			game.PowerHistory.Add(PowerHistoryBuilder.ShowEntity(target));
			game.PowerHistory.Add(PowerHistoryBuilder.HideEntity(target));
			target[GameTag.REVEALED] = 0;
			// ShowEntity with Zone = SETASIDE ????
		}

		// TODO: Posionous Block
		public static Func<bool, ICharacter, ICharacter, bool> PoisonousBlock
			=> delegate (bool history, ICharacter source, ICharacter target)
			{
				if (source[GameTag.POISONOUS] != 1)
					return false;

				if (history)
				{
					source.Game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, source.Id, "", -1,
						0)); //	SubOption = -1, TriggerKeyWord = POISONOUS
							 //[DebugPrintPower] META_DATA - Meta=TARGET Data = 0 Info=1
							 //[DebugPrintPower] Info[0] = [entityName=Goldshire Footman id=47 zone=PLAY zonePos=1 cardId=CS1_042 player=2]
				}

				target.ToBeDestroyed = true;


				if (history)
					source.Game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());

				return true;
			};
	}
#pragma warning restore CS1591 // Missing XML comment for publicly visible type or member
}
