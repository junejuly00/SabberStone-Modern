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
using SabberStoneCore.Model;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.Actions
{
	public static partial class Generic
#pragma warning disable CS1591 // Missing XML comment for publicly visible type or member
	{
		public static bool PlayCard(Controller c, IPlayable source, ICharacter target = null, int zonePosition = -1, int chooseOne = 0, bool skipPrePhase = false)
		{
			return PlayCardBlock.Invoke(c, source, target, zonePosition, chooseOne, skipPrePhase);
		}

		public static Func<Controller, IPlayable, ICharacter, int, int, bool, bool> PlayCardBlock
			=> delegate (Controller c, IPlayable source, ICharacter target, int zonePosition, int chooseOne, bool skipPrePhase)
			{
				// Skipping ordinary availability checks never authorizes unknown effects.
				if (source?.Card == null || !source.Card.Implemented)
					return false;
				// Preplay Phase : check the given source is playable
				if (!skipPrePhase)
					if (!PrePlayPhase.Invoke(c, source, target, zonePosition, chooseOne))
						return false;

				Game game = c.Game;
				bool history = game.History;

				// Start play block
				if (history)
					game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.PLAY, source.Id, "", 0, target?.Id ?? 0));

				game.CurrentEventData = new EventMetaData(source, target);

				// Pay Phase
				foreach (IPlayable held in c.HandZone)
					((Playable)held).CostAtLastFriendlyPlay = held.Cost;
				if (source is Playable quickdrawPlayable)
				{
					quickdrawPlayable.WasQuickdraw = quickdrawPlayable.EnteredHandTurn == game.Turn;
					quickdrawPlayable.PlayedCost = source.Cost;
				}
				CardSets.Standard.CardEventCounters.BeforePay(source);
				Model.Zones.BoardZone reserved = !(source is Minion) ? null
					: CardSets.Standard.WhirlingBladesCardsGen.OnEnemySide(source) ? c.Opponent.BoardZone : c.BoardZone;
				if (reserved != null)
					reserved.ReservedSlots++;
				if (!PayPhase.Invoke(c, source))
				{
					if (reserved != null)
						reserved.ReservedSlots--;
					return false;
				}
				CardSets.Standard.ThirdCardsGen.AfterPay(c);
				CardSets.Standard.HeroesCardsGen.AfterPay(c, source);
				if (source.Card[GameTag.OUTCAST] > 0)
					CardSets.Standard.KeywordCardsGen.ConsumeNextOutcastDiscount(c);
				foreach (IPlayable held in c.HandZone)
					if (held != source && ((Playable)source).PlayedCost > ((Playable)held).CostAtLastFriendlyPlay)
						((Playable)held).HasPlayedHigherCostWhileHeld = true;
				if (source is Playable finalePlayable)
					finalePlayable.WasFinale = c.RemainingMana == 0;

				bool echo = source.IsEcho;
				if (source.Card.Id == "TIME_600")
					source[CardSets.Standard.OtherCardsGen.CenteredShot] =
						source.Zone == c.HandZone && c.HandZone.Count % 2 == 1 && source.ZonePosition == c.HandZone.Count / 2 ? 1 : 0;

				// Record before removal or any play/summon trigger changes the hand.
				CardSets.Standard.OtherCardsGen.MarkAdjacentPlay(source);
				if (source is Playable played)
					played.WasOutcast = Conditions.SelfCondition.IsOutcastPosition.Eval(source);


				// remove from hand zone
				CardSets.Standard.RazorscaleCoreCardsGen.BeforeHandRemoval(source);
				CardSets.Standard.FortuneCardsGen.BeforePlay(source);
				CardSets.Standard.CraftHandCardsGen.BeforePlay(source);
				Minion dynamicStats = source as Minion;
				bool lockHandStats = dynamicStats?.Power?.HandStatBase != null && source.Zone == c.HandZone;
				int handAttack = 0, handHealth = 0;
				if (lockHandStats)
				{
					handAttack = dynamicStats.AttackDamage;
					handHealth = dynamicStats.BaseHealth;
					dynamicStats[GameTag.TAG_SCRIPT_DATA_NUM_1] = dynamicStats.Power.HandStatBase(dynamicStats);
				}
				int handPosition = source.Zone == c.HandZone ? source.ZonePosition : -1;
				bool wasTemporary = handPosition >= 0 && CardSets.Standard.EmeraldDreamMechanics.IsTemporary(source);
				if (handPosition >= 0)
					CardSets.Standard.SkittishSaucierCardsGen.RememberHandNeighbours(c, source, handPosition);
				bool mirage = handPosition >= 0 && source is Minion &&
					source.AppliedEnchantments?.Exists(e => e.Card.Id == "WW_337e") == true;
				if (!RemoveFromZone.Invoke(c, source))
				{
					if (reserved != null)
						reserved.ReservedSlots--;
					return false;
				}
				if (handPosition >= 0)
				{
					if (mirage)
						c.HandZone.Add(Entity.FromCard(c, Cards.FromId("WW_337t")), handPosition);
					CardSets.Standard.ShroomscavateCardsGen.AfterHandRemoval(c, source, handPosition);
					CardSets.Standard.RedAspectEssenceCardsGen.AfterHandRemoval(c, source, handPosition);
				}
				if (lockHandStats)
				{
					dynamicStats.AttackDamage = handAttack;
					dynamicStats.BaseHealth = handHealth;
				}

				c.NumCardsPlayedThisTurn++;
				c.LastCardPlayed = source.Id;
				Card playedCard = source.Card;

				// record played cards for effect of cards like Obsidian Shard and Lynessa Sunsorrow
				// or use graveyard instead with 'played' tag(or bool)?
				c.CardsPlayedThisTurn.Add(playedCard);
				CardSets.Standard.AuraCardsGen.RecordPlayedCard(c, source);
				c.PlayHistory.Add(new PlayHistoryEntry(in source, in target, in chooseOne));

				//// show entity
				//if (c.Game.History)
				//	c.Game.PowerHistory.Add(PowerHistoryBuilder.ShowEntity(source));

				// target is beeing set onto this gametag
				if (target != null)
				{
					source.CardTarget = target.Id;
					Trigger.ValidateTriggers(game, source, SequenceType.Target);
				}


				// Minions and spells record the play after their subtype confirms that it was not countered.
				// Other playable cards have no counter path and can be recorded before subtype resolution.
				if (!(source is Minion) && !(source is Spell))
					CardSets.Standard.CeaselessCardsGen.RecordEvent(game);

				bool combinesChoices = source.ChooseOne && CardSets.Standard.TitansBatchACardsGen.ConsumeChooseBoth(c);
				bool temporaryChoiceMarker = combinesChoices && source[GameTag.CHOOSE_BOTH] == 0;
				if (temporaryChoiceMarker)
					source[GameTag.CHOOSE_BOTH] = 1;
				Trigger.ValidateTriggers(game, source, SequenceType.PlayCard);
				if (reserved != null)
					reserved.ReservedSlots--;
				switch (source)
				{
					case Hero hero:
						PlayHero.Invoke(c, game, hero, target, chooseOne);
						break;
					case Location location:
						PlayLocation.Invoke(c, game, location, target, zonePosition);
						break;
					case Minion minion:
						PlayMinion.Invoke(c, game, minion, target, zonePosition, chooseOne);
						break;
					case Weapon weapon:
						PlayWeapon.Invoke(c, game, weapon, target, chooseOne);
						break;
					case Spell spell:
						PlaySpell.Invoke(c, game, spell, target, chooseOne);
						break;
				}

				if (temporaryChoiceMarker)
					source.NativeTags.Remove(GameTag.CHOOSE_BOTH);

				// "if you play it this turn" marks of the played card.
				CardSets.Standard.HandAndPlayMechanics.OnPlayed(game, c, source);
				CardSets.Standard.AnomaliesCardsGen.OnPlay(c, source);

				bool countered = CardSets.Standard.CounterAndCopyMechanics.IsCountered(source);
				if (!countered)
				{
					if (wasTemporary)
						CardSets.Standard.QuestSpecialCardsGen.OnTemporaryCardPlayed(c);
					CardSets.Standard.LichCardsGen.OnHauntedCardPlayed(game, c, source);
					CardSets.Standard.AngstyRhapsodyCardsGen.TrainingPlayed(game, c, source);
					CardSets.Standard.QueueCardsGen.RecordRunePlay(c, source, playedCard);
					CardSets.Standard.BadlandsCardsGen.OnQuickdrawPlayed(game, c, source);
				}
				if (echo && !countered)
				{
					var echoTags = new EntityData
					{
						{GameTag.GHOSTLY, 1}
					};
					IPlayable echoPlayable = Entity.FromCard(c, source.Card, echoTags, c.HandZone);
					echoPlayable[GameTag.DISPLAYED_CREATOR] = source.Id;

					c.Game.AuraUpdate();

					c.Game.GhostlyCards.Add(echoPlayable.Id);
				}

				if (!countered)
					AddSizeCopies(source);

				if (!c.IsComboActive)
					c.IsComboActive = true;

				c.NumOptionsPlayedThisTurn++;

				if (history)
				{
					if (source[GameTag.GHOSTLY] == 1)
						source[GameTag.GHOSTLY] = 0;
					game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
				}

				game.CurrentEventData = null;

				return true;
			};

		public static Func<Controller, IPlayable, ICharacter, int, int, bool> PrePlayPhase
			=> delegate (Controller c, IPlayable source, ICharacter target, int zonePosition, int chooseOne)
			{
				// fail-closed: reject unimplemented cards rather than executing as silent no-ops
				if (source.Card != null && !source.Card.Implemented)
				{
					c.Game.Log(LogLevel.ERROR, BlockType.ACTION, "PrePlayPhase", !c.Game.Logging ? "" : $"Cannot play card [{source.Card.Id}] {source.Card.Name} because it is not implemented (fail-closed).");
					return false;
				}

				if (!CardSets.Standard.CataclysmSpecialCardsGen.CostsOpponentHealth(source) &&
				    !CardSets.Standard.EffectsCardsGen.CostsCorpses(source) &&
				    !CardSets.Standard.ArmorCostMechanics.CostsArmor(source) &&
				    source.CostsHealth && source.Cost > 0 && c.Hero.Health < source.Cost)
					return false;

				// can't play because we got already board full
				// A Disguised minion played on the enemy side needs room on the opponent's board (CAP_004).
				if (source is Minion && (CardSets.Standard.WhirlingBladesCardsGen.OnEnemySide(source) ? c.Opponent.BoardZone : c.BoardZone).IsFull)
				{
					c.Game.Log(LogLevel.WARNING, BlockType.ACTION, "PrePlayPhase", !c.Game.Logging? "":$"Board has already {c.BoardZone.MaxSize} minions.");
					return false;
				}

				if (source is Location && (zonePosition < -1 || zonePosition > c.BoardZone.Count))
					return false;

				// set choose one option
				IPlayable subSource = chooseOne > 0 ? source.ChooseOnePlayables[chooseOne - 1] : source;
				if (chooseOne <= 0 && (c.ChooseBoth || source[GameTag.CHOOSE_BOTH] > 0 ||
				    source.ChooseOne && CardSets.Standard.TitansBatchACardsGen.IsChooseBothPending(c)) &&
					source is Playable choiceSource && choiceSource.CombinedChoiceTargeting is IPlayable combinedTargeting)
					subSource = combinedTargeting;

				// check if we can play this card and the target is valid
				if (!source.IsPlayableByPlayer || !subSource.IsPlayableByCardReq || !subSource.IsValidPlayTarget(target))
				{
					return false;
				}

				return true;
			};

		public static Func<Controller, IPlayable, bool> PayPhase
			=> delegate (Controller c, IPlayable source)
			{
				int cost = source.Cost;
				if (CardSets.Standard.CataclysmSpecialCardsGen.CostsOpponentHealth(source))
				{
					if (!CardSets.Standard.CataclysmSpecialCardsGen.PayOpponentHealth(source)) return false;
					if (CardSets.Standard.SpaceSpaceCardsGen.CostsCorpses(source))
						CardSets.Standard.SpaceSpaceCardsGen.ConsumeCorpseCost(source);
					return true;
				}
				if (CardSets.Standard.EffectsCardsGen.CostsCorpses(source))
				{
					if (source is Playable corpsePlayable) corpsePlayable.PlayedManaCost = 0;
					source[GameTag.TAG_LAST_KNOWN_COST_IN_HAND] = cost;
					if (!c.TrySpendCorpses(cost)) return false;
					if (CardSets.Standard.SpaceSpaceCardsGen.CostsCorpses(source))
						CardSets.Standard.SpaceSpaceCardsGen.ConsumeCorpseCost(source);
					return true;
				}
				bool costsArmor = CardSets.Standard.ArmorCostMechanics.CostsArmor(source);
				if (costsArmor && cost > c.Hero.Armor)
					return false;
				if (source is Playable playable)
				{
					playable.PlayedManaCost = source.CostsHealth || costsArmor
						? 0 : Math.Max(0, cost);
					if (playable.PlayedManaCost == 2)
						c.NumCardsPlayedForTwoMana++;
				}
				if (costsArmor)
				{
					source[GameTag.TAG_LAST_KNOWN_COST_IN_HAND] = cost;
					if (cost > 0)
						c.Hero.Armor -= cost;
					if (CardSets.Standard.LichCardsGen.CostsArmorMinion(source))
						CardSets.Standard.LichCardsGen.ConsumeArmorMinion(source);
					return true;
				}
				if (source.CostsHealth)
				{
					// Health costs bypass armor, immunity and damage triggers.
					source[GameTag.TAG_LAST_KNOWN_COST_IN_HAND] = cost;
					if (cost > 0)
					{
						c.Hero.Damage += cost;
						CardSets.Standard.CardEventCounters.OnHeroHealthChanged(c.Hero);
					}
					CardSets.Standard.LichCardsGen.ConsumeHealthMinion(source);
					return true;
				}
				if (cost > 0)
				{
					source[GameTag.TAG_LAST_KNOWN_COST_IN_HAND] = cost;
					int tempUsed = Math.Min(c.TemporaryMana, cost);
					if (tempUsed > 0) c.TemporaryMana -= tempUsed;
					c.UsedMana += cost - tempUsed;
					c.TotalManaSpentThisGame += cost;
					CardSets.Standard.MinotaurenMechanics.OnManaPaid(c, source, cost);
					OldGodMechanics.OnManaPaid(c, source, cost);
					CardSets.Standard.SunkenCardsGen.OnManaSpent(c, source, cost);
					NotifyManaSpent(c, source, cost);
				}
				c.Game.Log(LogLevel.INFO, BlockType.ACTION, "PayPhase", !c.Game.Logging? "":$"Paying {source} for {source.Cost} Mana, remaining mana is {c.RemainingMana}.");
				return true;
			};

		internal static void NotifyManaSpent(Controller controller, IPlayable source, int amount)
		{
			Game game = controller.Game;
			if (amount <= 0 || !game.TriggerManager.HasManaSpentTrigger) return;
			game.TaskQueue.StartEvent();
			game.TriggerManager.OnManaSpentTrigger(source);
			game.ProcessTasks();
			game.TaskQueue.EndEvent();
		}

		public static Func<Controller, Game, Hero, ICharacter, int, bool> PlayHero
			=> delegate (Controller c, Game game, Hero hero, ICharacter target, int chooseOne)
			{ 
				game.Log(LogLevel.INFO, BlockType.ACTION, "PlayHero", !game.Logging? "":$"{c.Name} plays Hero {hero} {(target != null ? "with target " + target : "to board")}.");


				Hero oldHero = c.Hero;
				// KEEP_HERO_CLASS: Deathwing replaces the hero while retaining the current class.
				if (hero.Card[(GameTag)3382] > 0)
					hero[GameTag.CLASS] = (int)c.HeroClass;
				hero[GameTag.ZONE] = (int)Zone.PLAY;
				//hero[GameTag.LINKED_ENTITY] = c.Hero.Id;
				//hero[GameTag.HEALTH] = oldHero[GameTag.HEALTH];
				hero.BaseHealth = oldHero.BaseHealth;
				//hero[GameTag.DAMAGE] = oldHero[GameTag.DAMAGE];
				hero.Damage = oldHero.Damage;
				hero[GameTag.ARMOR] = oldHero[GameTag.ARMOR];
				hero.IsExhausted = oldHero.IsExhausted;

				Weapon weapon = oldHero.Weapon;
				// An equipped weapon keeps its effects, but its aura may apply to the hero being replaced.
				var weaponAura = weapon?.OngoingEffect == null ? null : weapon.Power?.Aura;
				if (weaponAura != null)
					weapon.OngoingEffect.Remove();
				hero.Weapon = weapon;
				if (weapon != null)
				{
					hero.EquippedWeapon = weapon.Id;
					oldHero.Weapon = null;
					oldHero.EquippedWeapon = 0;
				}
				c.SetasideZone.Add(oldHero);
				//oldHero[GameTag.REVEALED] = 1;
				//c[GameTag.HERO_ENTITY] = hero.Id;
				c.SetasideZone.Add(oldHero.HeroPower);
				c.DropSecondHeroPower(oldHero);
				hero.HeroPower = (HeroPower) Entity.FromCard(c, Cards.GetHeroPower(hero.Card[GameTag.HERO_POWER]));
				hero.HeroPower.Power?.Trigger?.Activate(hero.HeroPower);

				c.Hero = hero;
				hero.TakeOverTriggers(oldHero);
				weaponAura?.Activate(weapon);
				hero.Power?.Trigger?.Activate(hero);
				if (hero.Card[GameTag.ARMOR] > 0)
					hero.GainArmor(hero, hero.Card[GameTag.ARMOR]);

				// - OnPlay Phase --> OnPlay Trigger (Illidan)
				//   (death processing, aura updates)
				game.TaskQueue.StartEvent();
				OnPlayTrigger.Invoke(game, hero);

				// - BattleCry Phase --> Battle Cry Resolves
				//   (death processing, aura updates)
				game.TaskQueue.StartEvent();
				bool shudderblock = hero.Card[GameTag.BATTLECRY] > 0 &&
					CardSets.Standard.KeywordCardsGen.ConsumeShudderblock(c);
				for (int repeat = 0; repeat < (shudderblock ? 3 : 1); repeat++)
					hero.ActivateTask(PowerActivation.POWER, target, chooseOne);
				// check if [LOE_077] Brann Bronzebeard aura is active
				if (c.ExtraBattlecry && !shudderblock)
				{
					hero.ActivateTask(PowerActivation.POWER, target);
				}
				if (hero.HeroPower.IsPassiveHeroPower)  // Valeera, ad hoc for now; Maybe revisit here for Bosses
					hero.HeroPower.ActivateTask();
				ProcessBattlecryTasks(c, shudderblock, hero);
				game.TaskQueue.EndEvent();

				game.DeathProcessingAndAuraUpdate();

				// - After Play Phase --> After play Trigger / Secrets (Mirror Entity)
				//   (death processing, aura updates)
				//hero.JustPlayed = false;
				game.TaskQueue.StartEvent();
				game.TriggerManager.OnAfterPlayCardTrigger(hero);
				game.ProcessTasks();
				game.TaskQueue.EndEvent();

				game.DeathProcessingAndAuraUpdate();

				return true;
			};

		public static Func<Controller, Game, Minion, ICharacter, int, int, bool> PlayMinion
			=> delegate (Controller c, Game game, Minion minion, ICharacter target, int zonePosition, int chooseOne)
			{
				Trigger.ValidateTriggers(game, minion, SequenceType.PlayMinion);

				game.Log(LogLevel.INFO, BlockType.ACTION, "PlayMinion", !game.Logging? "":$"{c.Name} plays Minion {minion} {(target != null ? "with target " + target : "to board")} " +
						 $"{(zonePosition > -1 ? "position " + zonePosition : "")}.");

				c.NumMinionsPlayedThisTurn++;
				// A Disguised minion played on the enemy side joins the opponent's board and becomes the opponent's
				// (replays: CONTROLLER changes before ZONE=PLAY); the play itself stays the player's.
				Controller side = CardSets.Standard.WhirlingBladesCardsGen.OnEnemySide(minion) ? c.Opponent : c;
				if (side != c)
				{
					minion.Controller = side;
					minion[GameTag.CONTROLLER] = side.PlayerId;
				}
				if (zonePosition > -1)
					zonePosition = Math.Min(zonePosition, side.BoardZone.Count);
				side.BoardZone.Add(minion, zonePosition);
				side.BoardZone.SpawnColossalAppendages(minion);

				// - PreSummon Phase --> PreSummon Phase Trigger (Tidecaller)
				//   (death processing, aura updates)
				// not Implemented

				// - OnPlay Phase --> OnPlay Trigger (Illidan)
				//   (death processing, aura updates)
				game.TaskQueue.StartEvent();
				game.TriggerManager.OnPlayMinionTrigger(minion);
				OnPlayTrigger.Invoke(game, minion);

				// Counter (MAW_006, TSC_032): the paid minion leaves the board before it is summoned (replays: SETASIDE).
				if (CardSets.Standard.CounterAndCopyMechanics.IsCountered(minion))
				{
					// A minion transformed as it entered the board (The Darkness, LOOT_526) is the event source now.
					if (minion.Zone != side.BoardZone && game.CurrentEventData?.EventSource is Minion transformed)
						minion = transformed;
					if (minion.Zone == side.BoardZone)
						CardSets.Standard.CounterAndCopyMechanics.RemoveCountered(side, minion);
					game.DeathProcessingAndAuraUpdate();  // drops its removed aura from game.Auras (clone)
					return true;
				}

				CardSets.Standard.CeaselessCardsGen.RecordEvent(game);
				CardSets.Standard.AnomaliesCardsGen.OnMinionPlayed(c);
				CardSets.Standard.TitansClosingCardsGen.OnMinionPlayed(c, minion);
				// - Summon Resolution Step (Work in Process)
				game.TaskQueue.StartEvent();
				game.TriggerManager.OnSummonTrigger(minion);
				game.ProcessTasks();
				game.TaskQueue.EndEvent();

				// Noggenfogger here
				if (target != null)
				{
					game.TaskQueue.StartEvent();
					game.TriggerManager.OnTargetTrigger(minion);
					game.ProcessTasks();
					game.TaskQueue.EndEvent();
					if (minion.CardTarget != target.Id)
						target = (ICharacter)game.IdEntityDic[minion.CardTarget];
				}

				// - BattleCry Phase --> Battle Cry Resolves
				//   (death processing, aura updates)
				game.TaskQueue.StartEvent();
				bool shudderblock = minion.HasBattleCry &&
					CardSets.Standard.KeywordCardsGen.ConsumeShudderblock(c);
				if (minion.Combo && c.IsComboActive)
				{
					int luckyCometRepeats = CardSets.Standard.DruidOfTheSaberCardsGen.ConsumeLuckyCometCombo(c, minion);
					minion.ActivateTask(PowerActivation.COMBO, target);
					if (c.ControllerAuraEffects[GameTag.EXTRA_MINION_BATTLECRIES_BASE] == 1)
						minion.ActivateTask(PowerActivation.COMBO, target);
					for (int repeat = 0; repeat < luckyCometRepeats; ++repeat)
						minion.ActivateTask(PowerActivation.COMBO, target);
				}
				else
					for (int repeat = 0; repeat < (shudderblock ? 3 : 1); repeat++)
						minion.ActivateTask(PowerActivation.POWER, target, chooseOne);

				// check if [LOE_077] Brann Bronzebeard aura is active, or the Dark Gift Rude Awakening (EDR_100t7e);
				// the two do not stack.
				if ((c.ExtraBattlecry || CardSets.Standard.EmeraldDreamMechanics.BattlecryTwice(minion)) &&
				    minion.HasBattleCry && !shudderblock)
				{
					minion.ActivateTask(PowerActivation.POWER, target, chooseOne);
				}

				// Disguised on the enemy side (JAIL_452): the Overload goes to the minion's new controller (replays).
				OverloadBlock(CardSets.Standard.WhirlingBladesCardsGen.OnEnemySide(minion) ? c.Opponent : c, minion, game.History);

				ProcessBattlecryTasks(c, shudderblock, minion);
				game.TaskQueue.EndEvent();

				game.DeathProcessingAndAuraUpdate();

				minion = (Minion)game.CurrentEventData.EventSource;

				// - After Play Phase --> After play Trigger / Secrets (Mirror Entity)
				//   (death processing, aura updates)
				//minion.JustPlayed = false;
				game.TaskQueue.StartEvent();
				game.TriggerManager.OnAfterPlayMinionTrigger(minion);
				// Dark Gift Living Nightmare (EDR_100t5e): an enchantment trigger is re-activated when the minion
				// enters the board, after the PlayMinion triggers were validated, so it is resolved here.
				CardSets.Standard.EmeraldDreamMechanics.LivingNightmare(game, minion);
				game.ProcessTasks();
				game.TaskQueue.EndEvent();

				// - After Summon Phase --> After Summon Trigger
				//   (death processing, aura updates)
				game.TaskQueue.StartEvent();
				game.TriggerManager.OnAfterPlayCardTrigger(minion);
				AfterSummonTrigger.Invoke(game, minion, null);
				game.ProcessTasks();
				game.TaskQueue.EndEvent();

				// Cost auras use the completed play's counters.
				if (minion.IsRace(Race.ELEMENTAL))
				{
					c.NumElementalsPlayedThisTurn++;
					CardSets.Standard.LightOfTheNewMoonCardsGen.UpdateElementalHints(c, c == game.CurrentPlayer);
				}
				if (minion.IsRace(Race.MURLOC))
					c.NumMurlocsPlayedThisGame++;

				game.DeathProcessingAndAuraUpdate();
				return true;
			};

		public static Func<Controller, Game, Location, ICharacter, int, bool> PlayLocation
			=> delegate (Controller c, Game game, Location location, ICharacter target, int zonePosition)
			{
				if (location == null || location.Card.Type != CardType.LOCATION ||
					location.Controller != c || location.Zone != null || c.BoardZone.IsFull ||
					(zonePosition < -1 || zonePosition > c.BoardZone.Count))
					return false;

				game.Log(LogLevel.INFO, BlockType.ACTION, "PlayLocation",
					!game.Logging ? "" : $"{c.Name} plays Location {location}.");
				c.BoardZone.Add(location, zonePosition);
				game.AuraUpdate();

				// Locations use the ordinary card-play trigger stream but do not
				// enter the minion summon, battlecry, or death phases.
				game.TaskQueue.StartEvent();
				OnPlayTrigger.Invoke(game, location);

				game.TaskQueue.StartEvent();
				game.TriggerManager.OnAfterPlayCardTrigger(location);
				game.ProcessTasks();
				game.TaskQueue.EndEvent();
				game.DeathProcessingAndAuraUpdate();
				return true;
			};

		public static Func<Controller, Game, Spell, ICharacter, int, bool> PlaySpell
			=> delegate (Controller c, Game game, Spell spell, ICharacter target, int chooseOne)
			{
				spell[CardSets.Standard.LightOfTheNewMoonCardsGen.ManualSpellInProgress] = 1;
				spell[CardSets.Standard.LightOfTheNewMoonCardsGen.TherazaneSpell] = 0;
				spell[CardSets.Standard.LightOfTheNewMoonCardsGen.ManualSpellResolutions] = 0;
				Trigger.ValidateTriggers(game, spell, SequenceType.PlaySpell);

				if (game.History)
				{
					if (spell.IsSecret || spell.IsQuest || spell.IsSidequest || spell.IsObjective)
						spell[GameTag.ZONE] = (int)Zone.SECRET;
					else
						spell[GameTag.ZONE] = (int)Zone.PLAY;
				}

				// - OnPlay Phase --> OnPlay Trigger (Illidan)
				//   (death processing, aura updates)
				game.TaskQueue.StartEvent();
				game.TriggerManager.OnCastSpellTrigger(spell);
				OnPlayTrigger.Invoke(game, spell);

				game.Log(LogLevel.INFO, BlockType.ACTION, "PlaySpell", !game.Logging? "":$"{c.Name} plays Spell {spell} {(target != null ? "with target " + target.Card : "to board")}.");

				// check the spell is countered
				if (spell.IsCountered)
				{
					game.Log(LogLevel.INFO, BlockType.ACTION, "PlaySpell", !game.Logging ? "" : $"Spell {spell} has been countred.");
					if (spell[CardSets.Standard.CounterCopiesCardsGen.CounteredByOkani] != 0)
						c.SetasideZone.Add(spell);
					else if (!CardSets.Standard.HeroesCardsGen.ReturnTrappedSpell(game, c, spell))
						c.GraveyardZone.Add(spell);
				}
				else
				{
					CardSets.Standard.CeaselessCardsGen.RecordEvent(game);
					// check Spellbender and Mayor Noggenfogger
					if (target != null)
					{
						game.TaskQueue.StartEvent();
						int temp = game.CurrentEventData.EventNumber;
						game.CurrentEventData.EventNumber = chooseOne;
						game.TriggerManager.OnTargetTrigger(spell);
						game.ProcessTasks();
						game.CurrentEventData.EventNumber = temp;
						game.TaskQueue.EndEvent();
						if (target.Id != spell.CardTarget)
						{
							target = (ICharacter)spell.Game.IdEntityDic[spell.CardTarget];
							game.Log(LogLevel.DEBUG, BlockType.ACTION, "PlaySpell", !game.Logging ? "" : $"trigger Spellbender Phase. Target of {spell} is changed to {target}.");
						}
					}

					CastSpell.Invoke(c, game, spell, target, chooseOne);
					game.DeathProcessingAndAuraUpdate();
				}
				
				// trigger After Play Phase
				game.Log(LogLevel.DEBUG, BlockType.ACTION, "PlaySpell", !game.Logging? "":"trigger After Play Phase");
				game.TaskQueue.StartEvent();
				game.TriggerManager.OnAfterCastTrigger(spell);
				game.TriggerManager.OnAfterPlayCardTrigger(spell);
				game.ProcessTasks();
				game.TaskQueue.EndEvent();
				spell[CardSets.Standard.LightOfTheNewMoonCardsGen.ManualSpellInProgress] = 0;
				spell[CardSets.Standard.LightOfTheNewMoonCardsGen.TherazaneSpell] = 0;
				spell[CardSets.Standard.LightOfTheNewMoonCardsGen.ManualSpellResolutions] = 0;

				c.NumSpellsPlayedThisGame++;
				if (spell.IsSecret)
					c.NumSecretsPlayedThisGame++;

				game.DeathProcessingAndAuraUpdate();

				return true;
			};

		public static Func<Controller, Game, Weapon, ICharacter, int, bool> PlayWeapon
			=> delegate (Controller c, Game game, Weapon weapon, ICharacter target, int chooseOne)
			{
				game.Log(LogLevel.INFO, BlockType.ACTION, "PlayWeapon", !game.Logging ? "" : $"{c.Hero} gets Weapon {c.Hero.Weapon}.");

				//c.Hero.AddWeapon(weapon);

				if (game.History)
					weapon[GameTag.ZONE] = (int) Zone.PLAY;

				// - OnPlay Phase --> OnPlay Trigger (Illidan)
				//   (death processing, aura updates)
				game.TaskQueue.StartEvent();
				OnPlayTrigger.Invoke(game, weapon);

				// not sure... need some test
				weapon.Card.Power?.Aura?.Activate(weapon);
				weapon.Card.Power?.Trigger?.Activate(weapon);


				if (target != null)
				{
					game.TaskQueue.StartEvent();
					game.TriggerManager.OnTargetTrigger(weapon);
					game.ProcessTasks();
					game.TaskQueue.EndEvent();
					if (target.Id != weapon.CardTarget)
						target = (ICharacter) weapon.Game.IdEntityDic[weapon.CardTarget];
				}

				OverloadBlock(c, weapon, game.History);

				// - Equipping Phase --> Resolve Battlecry, OnDeathTrigger
				// activate battlecry
				if (game.History)
					game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.POWER, weapon.Id, "", -1, 0));

				game.TaskQueue.StartEvent();
				var activation = weapon.Combo && c.IsComboActive && weapon.Power?.ComboTask != null
					? PowerActivation.COMBO : PowerActivation.POWER;
				bool shudderblock = weapon.Card[GameTag.BATTLECRY] > 0 &&
					CardSets.Standard.KeywordCardsGen.ConsumeShudderblock(c);
				for (int repeat = 0; repeat < (shudderblock ? 3 : 1); repeat++)
					weapon.ActivateTask(activation, target, chooseOne);
				if (c.ExtraBattlecry && weapon.Card[GameTag.BATTLECRY] == 1 && !shudderblock)
					weapon.ActivateTask(activation, target, chooseOne);
				ProcessBattlecryTasks(c, shudderblock, weapon);
				game.TaskQueue.EndEvent();

				if (game.History)
					game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());

				// equip new weapon here
				game.TaskQueue.StartEvent();
				// destroy old weapon
				// equip new weapon
				// weapon's deathrattle task queues up here
				c.Hero.AddWeapon(weapon);
				game.ProcessTasks();
				game.TaskQueue.EndEvent();

				// deathprocessing;
				game.DeathProcessingAndAuraUpdate();

				// trigger After Play Phase
				game.Log(LogLevel.DEBUG, BlockType.ACTION, "PlayWeapon", !game.Logging? "":"trigger After Play Phase");
				game.TaskQueue.StartEvent();
				game.TriggerManager.OnAfterPlayCardTrigger(weapon);
				game.ProcessTasks();
				game.TaskQueue.EndEvent();

				game.DeathProcessingAndAuraUpdate();

				c.NumWeaponsPlayedThisGame++;

				return true;
			};

		private static Action<Game, IPlayable> OnPlayTrigger
			=> delegate (Game game, IPlayable playable)
			{
				//playable.JustPlayed = true;
				game.TriggerManager.OnPlayCardTrigger(playable);
				game.ProcessTasks();
				game.TaskQueue.EndEvent();

				game.DeathProcessingAndAuraUpdate();
			};
	}
#pragma warning restore CS1591 // Missing XML comment for publicly visible type or member
}
