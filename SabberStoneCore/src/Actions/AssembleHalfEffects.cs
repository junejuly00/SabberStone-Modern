// SPDX-License-Identifier: AGPL-3.0-or-later

// explicit half-effect registry.
//
// This file is deliberately conservative.  A source Power is reused only for
// the slot selected by the half grammar.  For source cards absent from the
// ordinary CardDefs registry, only effects whose target and timing are
// unambiguous are synthesized.  Unknown text is returned as null and the
// Assemble compiler rejects it; it is never converted into a vanilla task.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SabberStoneCore.Auras;
using SabberStoneCore.CardSets.Standard;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.Actions
{
	/// <summary>
	/// Normalized source-half lookup used by AssembleHalfCompiler.  It is not a
	/// second card registry: source cards remain private template metadata.
	/// </summary>
	internal static class AssembleHalfEffects
	{
		/// <summary>
		/// Builds only the independent bottom-half effect.  This entry point is
		/// intentionally separate from ResolvePower: a source Power may contain
		/// the source card's own trigger/condition and must not be copied when the
		/// Assemble shell supplies a different top half.
		/// </summary>
		internal static ISimpleTask Bottom(Card source)
		{
			return source == null ? null : Effect(source.Id, AssembleHalfCompiler.Second(source));
		}

		internal static Power ResolvePower(Card source)
		{
			if (source == null)
				return null;
			if (source.Power != null)
				return source.Power;

			// A donor that exists in the game only as its CORE_ reprint runs the reprint's Power (same text).
			Card registered = null;
			foreach (string id in new[] { source.Id, "CORE_" + source.Id })
			{
				try { registered = Cards.FromId(id); }
				catch (KeyNotFoundException) { continue; }
				if (registered?.Power != null)
					return registered.Power;
			}

			string first = AssembleHalfCompiler.First(source);
			string second = AssembleHalfCompiler.Second(source);
			return SyntheticPower(source.Id, first, second);
		}

		/// <summary>
		/// Target requirements belong to the executable bottom effect only when
		/// the top half is a play-time activation.  A trigger/deathrattle fires
		/// from an event and therefore cannot inherit the donor's Battlecry drag
		/// target.  Text inference covers absent donors; native requirements are
		/// preferred when the donor is registered.
		/// </summary>
		internal static Dictionary<PlayReq, int> ComposePlayRequirements(
			string first, string second, Card secondSource)
		{
			var result = new Dictionary<PlayReq, int>();
			string top = Clean(first).ToLowerInvariant();
			if (!HasEvent(top, "battlecry") && !Has(top, "combo"))
				return result;

			if (secondSource != null)
				foreach (KeyValuePair<PlayReq, int> pair in secondSource.PlayRequirements)
					if (IsTargetRequirement(pair.Key)) result[pair.Key] = pair.Value;

			string bottom = Clean(second).ToLowerInvariant();
			if (!result.ContainsKey(PlayReq.REQ_TARGET_IF_AVAILABLE) && !result.ContainsKey(PlayReq.REQ_TARGET_TO_PLAY) &&
				(top.Contains(" to a minion") || top.Contains(" to an enemy") ||
				bottom.Contains(" to a minion") || bottom.Contains(" to an enemy") ||
				bottom.Contains(" target") || bottom.Contains("target.")))
				result[PlayReq.REQ_TARGET_IF_AVAILABLE] = 0;
			if ((top.Contains("to a minion") || bottom.Contains("to a minion") || top.Contains("enemy minion") ||
				bottom.Contains("to an enemy minion")) && result.ContainsKey(PlayReq.REQ_TARGET_IF_AVAILABLE) &&
				!result.ContainsKey(PlayReq.REQ_MINION_TARGET))
				result[PlayReq.REQ_MINION_TARGET] = 0;
			if ((top.Contains("to an enemy") || bottom.Contains("to an enemy")) && !result.ContainsKey(PlayReq.REQ_ENEMY_TARGET))
				result[PlayReq.REQ_ENEMY_TARGET] = 0;
			if (bottom.Contains("to a friendly") && !result.ContainsKey(PlayReq.REQ_FRIENDLY_TARGET))
				result[PlayReq.REQ_FRIENDLY_TARGET] = 0;
			return result;
		}

		private static bool IsTargetRequirement(PlayReq req)
		{
			switch (req)
			{
				case PlayReq.REQ_MINION_TARGET:
				case PlayReq.REQ_FRIENDLY_TARGET:
				case PlayReq.REQ_ENEMY_TARGET:
				case PlayReq.REQ_DAMAGED_TARGET:
				case PlayReq.REQ_FROZEN_TARGET:
				case PlayReq.REQ_CHARGE_TARGET:
				case PlayReq.REQ_TARGET_WITH_RACE:
				case PlayReq.REQ_TARGET_TO_PLAY:
				case PlayReq.REQ_NONSTEALTH_ENEMY_TARGET:
				case PlayReq.REQ_HERO_TARGET:
				case PlayReq.REQ_TARGET_TAUNTER:
				case PlayReq.REQ_CAN_BE_ATTACKED:
				case PlayReq.REQ_TARGET_MAGNET:
				case PlayReq.REQ_HERO_OR_MINION_TARGET:
				case PlayReq.REQ_CAN_BE_TARGETED_BY_SPELLS:
				case PlayReq.REQ_TARGET_FOR_COMBO:
				case PlayReq.REQ_TARGET_FOR_NO_COMBO:
				case PlayReq.REQ_ENEMY_TARGET_NOT_IMMUNE:
				case PlayReq.REQ_MINION_OR_ENEMY_HERO:
				case PlayReq.REQ_TARGET_WITH_BATTLECRY:
				case PlayReq.REQ_TARGET_WITH_DEATHRATTLE:
				case PlayReq.REQ_STEALTHED_TARGET:
				case PlayReq.REQ_DAMAGED_TARGET_UNLESS_COMBO:
				case PlayReq.REQ_TARGET_NOT_UNTOUCHABLE:
				case PlayReq.REQ_LOCATION_TARGET:
				case PlayReq.REQ_LOCATION_OR_MINION_TARGET:
				case PlayReq.REQ_TARGET_SILVER_HAND_RECRUIT:
				case PlayReq.REQ_TARGET_MAX_COST:
				case PlayReq.REQ_TARGET_WITH_SPELL_SCHOOL:
				case PlayReq.REQ_TARGET_IS_NON_TITAN:
				case PlayReq.REQ_TARGET_EXACT_ATTACK:
				case PlayReq.REQ_TARGET_HAS_END_OF_TURN_POWER_TO_TRIGGER_THIS_TURN:
				case PlayReq.REQ_TARGET_NOT_IN_PLAY:
				case PlayReq.REQ_TARGET_HEALTH_LESS_THAN_EQUAL_MY_HEALTH:
				case PlayReq.REQ_SPELL_TARGET:
				case PlayReq.REQ_TARGET_HAS_BONUS_EFFECT:
					return true;
				default:
					return false;
			}
		}

		/// <summary>
		/// Kindred is a condition on the top half, not a keyword to copy into the
		/// donor's ordinary task.  Keep the exact LocationAndEnchantFixture history predicate and make
		/// the donor task a no-op when the assembled card is not kindred-active.
		/// </summary>
		internal static ISimpleTask WrapKindred(string first, ISimpleTask task)
		{
			if (task == null || !Clean(first).ToLowerInvariant().Contains("kindred"))
				return task;
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (source is IPlayable playable)
				{
					int count = EmeraldDreamMechanics.KindredCount(controller, playable.Card);
					for (int i = 0; i < count; i++)
						task.Process(game, controller, source, target, stack);
				}
			});
		}

		/// <summary>Outcast is a condition on the top half: the effect only runs when the card was played from an edge of the hand.</summary>
		internal static ISimpleTask WrapOutcast(ISimpleTask task)
		{
			if (task == null) return null;
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (source is IPlayable playable && SelfCondition.IsOutcast.Eval(playable))
				{
					task.State = TaskState.READY;
					task.Process(game, controller, source, target, stack);
				}
			});
		}

		internal static IAura TopAura(string text)
		{
			string value = Clean(text).ToLowerInvariant();
			if (value.Contains("your hero is immune"))
				return new Aura(AuraType.HERO, Effects.Immune);
			if (value.Contains("costs (1) less for each minion that died this turn"))
				return AdaptiveCostEffect.NumEachMinionDiedThisTurn;
			return null;
		}

		private static Power SyntheticPower(string sourceId, string first, string second)
		{
			string firstText = Clean(first);
			ISimpleTask effect = Effect(sourceId, second);
			Power power = new Power();
			bool battlecry = Has(firstText, "battlecry");
			bool deathrattle = Has(firstText, "deathrattle");
			bool combo = Has(firstText, "combo");

			if (battlecry)
				power.PowerTask = effect;
			if (deathrattle)
				power.DeathrattleTask = effect;
			if (combo)
				power.ComboTask = effect;

			if (!battlecry && !deathrattle && !combo && IsTriggerText(firstText))
			{
				power.PowerTask = effect;
				power.Trigger = TriggerShell(firstText, effect);
			}
			else if (!battlecry && !deathrattle && !combo)
				power.PowerTask = effect;

			// Cards such as "Battlecry and Deathrattle" use the same source
			// effect in two independently activated slots.  The task is stateless
			// for the supported factories below, so this is safe and mirrors the
			// native generated definitions.
			return power.PowerTask != null || power.DeathrattleTask != null ||
				power.ComboTask != null || power.Trigger != null ? power : null;
		}

		internal static Trigger TriggerShell(string text, ISimpleTask task)
		{
			TriggerType type;
			TriggerSource source;
			SelfCondition condition = null;
			Func<IPlayable, IEntity, bool> ownerCondition = null;
			string value = Clean(text).ToLowerInvariant();

			if (value.Contains("after your hero attacks"))
			{
				type = TriggerType.AFTER_ATTACK;
				source = TriggerSource.HERO;
			}
			else if (value.Contains("after this attacks") || value.Contains("whenever this attacks"))
			{
				type = TriggerType.AFTER_ATTACK;
				source = TriggerSource.SELF;
				if (value.Contains("and survives"))
					condition = new SelfCondition(p => !p.ToBeDestroyed && p.Game.CurrentEventData?.EventTarget is Minion);
			}
			else if (value.Contains("after you restore health"))
			{
				type = TriggerType.HEAL;
				source = TriggerSource.FRIENDLY;
				condition = SelfCondition.IsEventSourceFriendly;
			}
			else if (value.Contains("after you cast") || value.Contains("whenever you cast") ||
				value.Contains("after a spell"))
			{
				type = TriggerType.AFTER_CAST;
				source = TriggerSource.FRIENDLY;
				if (value.Contains("cast a spell on a minion"))
					condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is Minion);
			}
			else if (value.Contains("after you play a minion") || value.Contains("after you play another minion"))
			{
				type = TriggerType.AFTER_PLAY_MINION;
				source = TriggerSource.FRIENDLY;
			}
			else if (value.Contains("after you use your hero power"))
			{
				type = TriggerType.INSPIRE;
				source = TriggerSource.HERO_POWER;
			}
			else if (value.Contains("after a card enters your hand") || value.Contains("enters your hand"))
			{
				// ZoneTrigger receives the card entity after it has entered the
				// destination zone.  The source filter keeps the event on this
				// controller; the exact "except from this" owner comparison is not
				// representable by SelfCondition and remains a documented residual.
				type = TriggerType.ZONE;
				source = TriggerSource.FRIENDLY;
				condition = new SelfCondition(p => p.Zone is HandZone);
			}
			else if (value.Contains("after a friendly undead dies"))
			{
				type = TriggerType.DEATH;
				source = TriggerSource.MINIONS;
				condition = SelfCondition.IsRace(Race.UNDEAD);
			}
			else if (value.Contains("after an enemy minion dies"))
			{
				type = TriggerType.DEATH;
				source = TriggerSource.OP_MINIONS;
			}
			else if (value.Contains("whenever your hero takes damage on your turn"))
			{
				type = TriggerType.TAKE_DAMAGE;
				source = TriggerSource.HERO;
			}
			else if (value.Contains("you play another minion you've already played"))
			{
				type = TriggerType.AFTER_PLAY_MINION;
				source = TriggerSource.FRIENDLY;
				// The trigger's sender is the minion that was played; the owner condition compares it with the play history
				// (the current play is already recorded, so "already played" means two or more entries).
				ownerCondition = (owner, sender) => sender is Minion played && played != owner &&
					owner.Controller.PlayHistory.Count(h => h.SourceCard.Id == played.Card.Id) > 1;
			}
			else if (value.Contains("after this takes damage") || value.Contains("whenever this takes damage"))
			{
				type = TriggerType.TAKE_DAMAGE;
				source = TriggerSource.SELF;
			}
			else if (value.Contains("after a friendly minion loses divine shield"))
			{
				type = TriggerType.LOSE_DIVINE_SHIELD;
				source = TriggerSource.MINIONS;
			}
			else if (value.Contains("whenever you draw a card"))
			{
				type = TriggerType.DRAW;
				source = TriggerSource.FRIENDLY;
			}
			else if (value.Contains("after you summon an elemental") || value.Contains("after a friendly minion is summoned"))
			{
				type = TriggerType.AFTER_SUMMON;
				source = TriggerSource.FRIENDLY;
				if (value.Contains("after you summon an elemental"))
					condition = SelfCondition.IsRace(Race.ELEMENTAL);
			}
			else if (value.Contains("at the start of your turn"))
			{
				type = TriggerType.TURN_START;
				source = TriggerSource.FRIENDLY;
			}
			else if (value.Contains("at the start of every player's turn"))
			{
				type = TriggerType.TURN_START;
				source = TriggerSource.ALL;
			}
			else if (value.Contains("at the end of your turn"))
			{
				type = TriggerType.TURN_END;
				source = TriggerSource.FRIENDLY;
			}
			else if (value.Contains("at the end of each turn") || value.Contains("at the end of every player's turn"))
			{
				type = TriggerType.TURN_END;
				source = TriggerSource.ALL;
			}
			else
				return null;

			return new Trigger(type)
			{
				TriggerSource = source,
				TriggerActivation = TriggerActivation.PLAY,
				Condition = condition,
				OwnerCondition = ownerCondition ?? (value.Contains("if this is at full health")
					? (Func<IPlayable, IEntity, bool>)((owner, sender) => owner is ICharacter character && character.Damage == 0)
					: value.Contains("on your turn")
						? (owner, sender) => owner.Controller == owner.Game.CurrentPlayer
						: null),
				SingleTask = task
			};
		}

		private static ISimpleTask Effect(string sourceId, string text)
		{
			string value = Clean(text).ToLowerInvariant();
			if (value.Length == 0)
				return null;

			// These are bottom-only factories.  Keep them ahead of the broad text
			// matchers below: the top half owns the event/condition, while this task
			// must contain only the replacement effect.
			if (value.Contains("the next demon you play costs (2) less"))
				return new AddEnchantmentTask("BT_416e", EntityType.CONTROLLER);
			if (value.Contains("your minions cost (5) this game"))
				return new AddEnchantmentTask("TLC_257e1", EntityType.CONTROLLER);
			if (value.Contains("your opponent's spells cost (1) more next turn"))
				return new AddEnchantmentTask("SCH_713e", EntityType.OP_CONTROLLER);
			if (value.Contains("summon a random minion from the past"))
				return new CustomTask((g, c, s, t, st) =>
				{
					Card[] pool = DarkGiftCardsGen.PastPool().Where(p => p.Type == CardType.MINION).ToArray();
					if (pool.Length == 0)
						return;
					g.OnRandomHappened(true);
					GoldwingMinionsCardsGen.Summon(g, c, s, pool[g.Random.Next(pool.Length)]);
				});
			if (value.Contains("get a random 5-cost minion from the past"))
				return new CustomTask((g, c, s, t, st) =>
				{
					Card[] pool = DarkGiftCardsGen.PastPool()
						.Where(p => p.Type == CardType.MINION && p.Cost == 5).ToArray();
					if (pool.Length == 0)
						return;
					g.OnRandomHappened(true);
					GoldwingMinionsCardsGen.AddToHand(c, s, pool[g.Random.Next(pool.Length)]);
				});
			if (value.Contains("discover a blood rune card"))
				return new CustomTask((g, c, s, t, st) =>
				{
					if (!(s is IPlayable playable))
						return;
					Card[] choices = EmeraldDreamMechanics.DiscoverChoices(g, c, p => p[GameTag.COST_BLOOD] > 0);
					EmeraldDreamMechanics.DiscoverWithDarkGift(g, c, playable, choices, gift: false);
				});
			if (value.Contains("summon a 2/2 medic"))
				return SummonToken("C72_" + sourceId + "_medic", "Medic", 2, 2, 2,
					Race.INVALID, GameTag.LIFESTEAL, 1);
			if (value.Contains("summon a 3/6 water elemental"))
				return SummonToken("C72_" + sourceId + "_water_elemental", "Water Elemental", 3, 3, 6,
					Race.ELEMENTAL);
			if (value.Contains("summon a 2/1 defias bandit"))
				return SummonTokenWithNativeFallback("EX1_131t", "C72_" + sourceId + "_defias_bandit",
					"Defias Bandit", 1, 2, 1, Race.INVALID);
			if (value.Contains("summon a 1/1 demon with") && value.Contains("rush"))
				return SummonToken("C72_" + sourceId + "_felbat", "Felbat", 1, 1, 1,
					Race.DEMON, GameTag.RUSH, 1);
			if (value.Contains("summon two 4/4 dragons") && value.Contains("taunt"))
				return SummonToken("C72_" + sourceId + "_dragon", "Dragon", 4, 4, 4,
					Race.DRAGON, GameTag.TAUNT, 2);
			if (value.Contains("summon two 1/1 frail ghouls"))
				return SummonToken("C72_" + sourceId + "_frail_ghoul", "Frail Ghoul", 1, 1, 1,
					Race.UNDEAD, amount: 2);
			if (value.Contains("summon a 2/1 sizzling cinder"))
				return SummonToken("C72_" + sourceId + "_sizzling_cinder", "Sizzling Cinder", 1, 2, 1,
					Race.ELEMENTAL);
			if (value.Contains("summon two") && value.Contains("1/1 murlocs") && value.Contains("rush"))
				return SummonToken("C72_" + sourceId + "_murloc", "Murloc", 1, 1, 1,
					Race.MURLOC, GameTag.RUSH, 2);
			if (value.Contains("summon a 6/6 elemental dragon") && value.Contains("divine shield"))
				return SummonToken("C72_" + sourceId + "_elemental_dragon", "Elemental Dragon", 6, 6, 6,
					Race.DRAGON, GameTag.DIVINE_SHIELD, 1, additionalRace: Race.ELEMENTAL);
			if (value.Contains("summon a dragon with stats equal to this minion"))
				return SummonDragonWithSourceStats(sourceId);
			if (value.Contains("summon a copy of this at the end"))
				return DelayedSummonCopy();
			if (value.Contains("summon a copy of this") && value.Contains("secretly dies"))
				return SummonCopyThatDiesOnDamage();
			if (value == "summon a copy of this." || value == "summon a copy of this")
				return new SummonCopyTask(EntityType.SOURCE);
			if (value.Contains("summon 4 mana worth of random mechs"))
				return SummonManaWorth(4, Race.MECHANICAL);

			if (value.Contains("discover a spell to put on top of your deck"))
				return DiscoverToTopOfDeck(2);
			if (value.Contains("get a random") && value.Contains("1-cost spell"))
				return RandomToHand(card => card.Type == CardType.SPELL && card.Cost == 1);
			if (value.Contains("get a random") && value.Contains("legendary") && value.Contains("minion"))
				return RandomToHand(card => card.Type == CardType.MINION && card.Rarity == Rarity.LEGENDARY, 1);
			if (value.Contains("get a random") && value.Contains("deathrattle") && value.Contains("minion"))
				return RandomToHand(card => card.Type == CardType.MINION && card[GameTag.DEATHRATTLE] > 0, 2);
			if (value.Contains("get a random") && value.Contains("paladin card"))
				return RandomToHand(card => card.Class == CardClass.PALADIN, 2);
			if (value.Contains("get a random elemental") && value.Contains("reduce its cost by (3)"))
				return RandomToHand(card => card.Type == CardType.MINION && card.IsRace(Race.ELEMENTAL), 3);
			if (value.Contains("get a random holy spell") && value.Contains("reduce its cost by (3)"))
				return RandomToHand(card => card.Type == CardType.SPELL && card[GameTag.SPELL_SCHOOL] == 5, 3);
			if (value.Contains("get a random holy and shadow spell"))
				return RandomToHandTwice(card => card.Type == CardType.SPELL && card[GameTag.SPELL_SCHOOL] == 5,
					card => card.Type == CardType.SPELL && card[GameTag.SPELL_SCHOOL] == 6);
			if (value.Contains("get a void soul"))
				return AddCardToHand("JAIL_732");
			if (value.Contains("reduce the cost of the right-most card in your hand by (2)"))
				return ReduceRightMostHandCard(2);
			if (value.Contains("reduce the cost of a random card in your hand by (3)"))
				return ReduceRandomHand(3, card => true);
			if (value.Contains("give your hero divine shield"))
				return new SetGameTagTask(GameTag.DIVINE_SHIELD, 1, EntityType.HERO);
			if (value.Contains("give your hero +5 attack this turn"))
				return TemporaryHeroAttack(5);
			if (value.Contains("give your hero +3 attack this turn and 6 armor"))
				return ComplexTask.Create(TemporaryHeroAttack(3), new ArmorTask(6));
			if (value.Contains("give all minions and weapons in your hand +2 attack"))
				return BuffHandMinionsAndWeapons(2);
			if (value.Contains("give all spells in your hand and deck spell damage +1"))
				return BuffSpellDamageInHandAndDeck(1);
			if (value.Contains("equip a 2/2 sword"))
				return EquipExactSword();
			if (value.Contains("give +4/+4 to the top 3 minions in your deck"))
				return BuffTopDeckMinions(3, 4, 4);
			if (value.Contains("give taunt minions in your hand +2/+2"))
				return BuffHandMinions(2, 2, card => card[GameTag.TAUNT] > 0);
			if (value.Contains("reduce the cost of a random beast in your hand by (1)"))
				return ReduceRandomHand(1, card => card.Type == CardType.MINION && card.IsRace(Race.BEAST));
			if (value.Contains("reduce the cost of fel spells in your hand by (1)"))
				return ReduceHand(1, card => card.Type == CardType.SPELL && card[GameTag.SPELL_SCHOOL] == 7);
			if (value.Contains("set the attack and health of all enemy minions to 1"))
				return SetEnemyMinionsToOne();
			if (value.Contains("give your other minions rush"))
				return new SetGameTagTask(GameTag.RUSH, 1, EntityType.MINIONS_NOSOURCE);
			if (value.Contains("give your other minions with 2 or less attack +1/+1") && value.Contains("taunt"))
				return BuffLowAttackOtherMinions();
			if (value.Contains("give +1/+1 to each friendly minion of a different type"))
				return BuffDifferentMinionTypes();
			if (value.Contains("fill your opponent's board with") && value.Contains("random 1-cost minions"))
				return FillOpponentBoard(1);
			if (value.Contains("choose an animal companion to summon"))
				return AnimalCompanionChoice();
			if (value.Contains("summon a random animal companion"))
				return RandomAnimalCompanion();
			if (value.Contains("discover a 1-cost minion with a dark gift"))
				return DiscoverWithDarkGift(card => card.Type == CardType.MINION && card.Cost == 1);
			if (value.Contains("discover a spell that costs (5) or more"))
				return SafeCard("JAIL_123e") == null ? null : new DiscoverTask(DiscoverType.SPELL_COSTS_5_OR_MORE,
					new AddEnchantmentTask("JAIL_123e", EntityType.TARGET));
			if (value.Contains("discover a card with cost equal to your remaining mana crystals"))
				return DiscoverRemainingManaCost();
			if (value.Contains("get two random temporary") && value.Contains("2-cost minions"))
				return RandomTemporaryTwice(card => card.Type == CardType.MINION && card.Cost == 2);
			if (value.Contains("attack two random enemy minions"))
				return RandomAttackMany(EntityType.OP_MINIONS, 2);
			if (value.Contains("copy the lowest cost beast in your hand"))
				return CopyLowestCostBeast();

			if (value.Contains("choose a c'thun ability to trigger"))
				return CthunAbilityChoice();
			if (value.Contains("get a random dragon"))
				return ComplexTask.Create(
					new RandomCardTask(CardType.MINION, CardClass.INVALID, race: Race.DRAGON),
					new AddStackTo(EntityType.HAND));
			if (value.Contains("get a random outcast card"))
				return ComplexTask.Create(
					new RandomCardTask(CardType.INVALID, CardClass.INVALID, gameTagFilter: new[] { GameTag.OUTCAST }),
					new AddStackTo(EntityType.HAND));
			if (value.Contains("get a random card") && value.Contains("opponent's class"))
				return ComplexTask.Create(new RandomCardTask(EntityType.OP_HERO), new AddStackTo(EntityType.HAND));
			if (value.Contains("get a lightning bolt"))
				return AddCardToHand("CS2_037");

			if (value.Contains("gain taunt and divine shield"))
				return ComplexTask.Create(
					new SetGameTagTask(GameTag.TAUNT, 1, EntityType.SOURCE),
					new SetGameTagTask(GameTag.DIVINE_SHIELD, 1, EntityType.SOURCE));
			if (value.Contains("gain divine shield and lifesteal"))
				return ComplexTask.Create(
					new SetGameTagTask(GameTag.DIVINE_SHIELD, 1, EntityType.SOURCE),
					new SetGameTagTask(GameTag.LIFESTEAL, 1, EntityType.SOURCE));
			if (value.Contains("gain divine shield"))
				return new SetGameTagTask(GameTag.DIVINE_SHIELD, 1, EntityType.SOURCE);
			if (value.Contains("gain charge"))
				return new CustomTask((game, controller, source, target, stack) =>
				{
					source[GameTag.CHARGE] = 1;
					if (source is Minion minion) minion.IsExhausted = false;
				});
			if (value.Contains("spend 3 corpses") && value.Contains("gain reborn"))
				return SpendCorpsesForReborn();
			if (value.Contains("gain reborn"))
				return new SetGameTagTask(GameTag.REBORN, 1, EntityType.SOURCE);

			Match draw = Regex.Match(value, @"draw (\d+) cards?");
			if (draw.Success)
				return new DrawTask(int.Parse(draw.Groups[1].Value));
			if (value.Contains("draw a 1, 2, and 3-cost spell"))
				return DrawCostSpells(1, 2, 3);
			if (value.Contains("draw cards equal to this minion's attack"))
				return DrawEqualToSourceAttack();
			if (value.Contains("draw until you have 3 cards"))
				return DrawUntilHandSize(3);
			if (value.Contains("draw a minion"))
				return ComplexTask.DrawFromDeck(1, SelfCondition.IsMinion);
			if (value.Contains("draw a card"))
				return ComplexTask.DrawCardTask();

			Match armor = Regex.Match(value, @"gain (\d+) armor");
			if (armor.Success)
				return new ArmorTask(int.Parse(armor.Groups[1].Value));
			if (value.Contains("refresh 2 mana crystals"))
				return RefreshMana(2);
			if (value.Contains("refresh your mana crystals"))
				return new CustomTask((game, controller, source, target, stack) => controller.UsedMana = 0);
			if (value.Contains("both players gain an empty mana crystal"))
				return ComplexTask.Create(new ManaCrystalEmptyTask(1), new ManaCrystalEmptyTask(1, opponent: true));
			if (value.Contains("gain an empty mana crystal"))
				return new ManaCrystalEmptyTask(1);
			if (value.Contains("gain 1 mana crystal next turn only"))
				return new CustomTask((game, controller, source, target, stack) =>
					Generic.AddEnchantmentBlock(game, Cards.FromId("FIR_927e"), (IPlayable)source, controller));

			Match restore = Regex.Match(value, @"restore #?(\d+) health");
			if (restore.Success)
			{
				int amount = int.Parse(restore.Groups[1].Value);
				if (value.Contains("both heroes")) return new HealTask(amount, EntityType.HEROES);
				if (value.Contains("all friendly characters")) return new HealTask(amount, EntityType.FRIENDS);
				if (value.Contains("your hero")) return new HealTask(amount, EntityType.HERO);
			}

			Match damage = Regex.Match(value, @"deal (\d+) damage");
			if (damage.Success)
			{
				int amount = int.Parse(damage.Groups[1].Value);
				if (value.Contains("split among enemy minions"))
					return ComplexTask.DamageRandomTargets(amount, EntityType.OP_MINIONS, 1);
				if (value.Contains("split among all enemies"))
					return ComplexTask.DamageRandomTargets(amount, EntityType.ENEMIES, 1);
				if (value.Contains("all other minions")) return new DamageTask(amount, EntityType.ALLMINIONS_NOSOURCE);
				if (value.Contains("all enemy minions")) return new DamageTask(amount, EntityType.OP_MINIONS);
				if (value.Contains("all enemies")) return new DamageTask(amount, EntityType.ENEMIES);
				if (value.Contains("all minions")) return new DamageTask(amount, EntityType.ALLMINIONS);
				if (value.Contains("your hero")) return new DamageTask(amount, EntityType.HERO);
				if (value.Contains("enemy hero")) return new DamageTask(amount, EntityType.OP_HERO);
				if (value.Contains("to this minion")) return new DamageTask(amount, EntityType.SOURCE);
				if (value.Contains("to a minion") || value.Contains("to an enemy")) return new DamageTask(amount, EntityType.TARGET);
				if (value.Contains("random enemy minion")) return RandomDamage(amount, EntityType.OP_MINIONS, true);
				if (value.Contains("random enemy")) return RandomDamage(amount, EntityType.ENEMIES, true);
			}

			if (value.Contains("destroy all minions"))
				return new DestroyTask(EntityType.ALLMINIONS);
			if (value.Contains("destroy a random enemy minion"))
				return RandomDestroy(EntityType.OP_MINIONS);

			if (value.Contains("attack a random enemy minion"))
				return RandomAttack(EntityType.OP_MINIONS);
			if (value.Contains("attack a random enemy"))
				return RandomAttack(EntityType.ENEMIES);
			if (value.Contains("force all enemy minions to attack this"))
				return ForceEnemyAttacks();
			if (value.Contains("give your hero this minion's attack"))
				return GiveHeroSourceAttack();
			if (value.Contains("refresh mana crystals equal to this minion's attack"))
				return RefreshManaBySourceAttack();
		if (value.Contains("give this minion's attack to a random friendly minion"))
				return GiveSourceAttackToRandomFriendly();
			if (value.Contains("this minion's attack damage split among all enemies"))
				return ComplexTask.Create(
					new GetGameTagTask(GameTag.ATK, EntityType.SOURCE),
					new EnqueueNumberTask(ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 1)));

			if (value.Contains("gain +2/+2 for each damaged minion"))
				return new CustomTask((game, controller, source, target, stack) =>
				{
					int count = controller.BoardZone.Count(m => m.Damage > 0) +
						controller.Opponent.BoardZone.Count(m => m.Damage > 0);
					if (count > 0 && source is ICharacter character)
					{
						Effects.Attack_N(2 * count).ApplyTo(character);
						Effects.Health_N(2 * count).ApplyTo(character);
					}
				});
			Match attackHealth = Regex.Match(value, @"gain \+(\d+)\s*/\s*\+(\d+)");
			if (attackHealth.Success)
				return AdjustTask(EntityType.SOURCE, int.Parse(attackHealth.Groups[1].Value), int.Parse(attackHealth.Groups[2].Value));
			Match attack = Regex.Match(value, @"gain \+(\d+) attack");
			if (attack.Success)
				return AdjustTask(EntityType.SOURCE, int.Parse(attack.Groups[1].Value), 0);
			Match health = Regex.Match(value, @"gain \+(\d+) health");
			if (health.Success)
				return AdjustTask(EntityType.SOURCE, 0, int.Parse(health.Groups[1].Value));
			if (value.Contains("double this minion's attack"))
				return DoubleStat(GameTag.ATK);
			if (value.Contains("double this minion's health"))
				return DoubleStat(GameTag.HEALTH);

			if (value.Contains("give your other minions +"))
			{
				Match buff = Regex.Match(value, @"give your other minions \+(\d+)\s*/\s*\+(\d+)");
				if (buff.Success)
					return AdjustTask(EntityType.MINIONS_NOSOURCE, int.Parse(buff.Groups[1].Value), int.Parse(buff.Groups[2].Value));
				Match healthBuff = Regex.Match(value, @"give your other minions \+(\d+) health");
				if (healthBuff.Success)
					return AdjustTask(EntityType.MINIONS_NOSOURCE, 0, int.Parse(healthBuff.Groups[1].Value));
				Match attackBuff = Regex.Match(value, @"give your other minions \+(\d+) attack");
				if (attackBuff.Success)
					return AdjustTask(EntityType.MINIONS_NOSOURCE, int.Parse(attackBuff.Groups[1].Value), 0);
			}
			Match minionBuff = Regex.Match(value, @"give your minions \+(\d+)\s*/\s*\+(\d+)");
			if (minionBuff.Success)
				return AdjustTask(EntityType.MINIONS, int.Parse(minionBuff.Groups[1].Value), int.Parse(minionBuff.Groups[2].Value));
			Match minionAttack = Regex.Match(value, @"give your minions \+(\d+) attack");
			if (minionAttack.Success)
				return AdjustTask(EntityType.MINIONS, int.Parse(minionAttack.Groups[1].Value), 0);
			Match leadingHandBuff = Regex.Match(value, @"give \+(\d+)\s*/\s*\+(\d+) to (?:all )?minions in your hand");
			if (leadingHandBuff.Success)
				return AdjustTask(EntityType.HAND, int.Parse(leadingHandBuff.Groups[1].Value), int.Parse(leadingHandBuff.Groups[2].Value));
			Match leadingOtherBuff = Regex.Match(value, @"give \+(\d+)\s*/\s*\+(\d+) to your other minions");
			if (leadingOtherBuff.Success)
				return AdjustTask(EntityType.MINIONS_NOSOURCE, int.Parse(leadingOtherBuff.Groups[1].Value), int.Parse(leadingOtherBuff.Groups[2].Value));
			Match leadingMinionBuff = Regex.Match(value, @"give \+(\d+)\s*/\s*\+(\d+) to (?:each )?(?:of )?your minions");
			if (leadingMinionBuff.Success)
				return AdjustTask(EntityType.MINIONS, int.Parse(leadingMinionBuff.Groups[1].Value), int.Parse(leadingMinionBuff.Groups[2].Value));
			Match adjacent = Regex.Match(value, @"give adjacent minions \+(\d+)\s*/\s*\+(\d+)");
			if (adjacent.Success)
				return AdjacentBuff(int.Parse(adjacent.Groups[1].Value), int.Parse(adjacent.Groups[2].Value));
			if (value.Contains("give all minions in your hand +"))
			{
				Match buff = Regex.Match(value, @"give all minions in your hand \+(\d+)\s*/\s*\+(\d+)");
				if (buff.Success)
					return AdjustTask(EntityType.HAND, int.Parse(buff.Groups[1].Value), int.Parse(buff.Groups[2].Value));
			}
			Match handBuff = Regex.Match(value, @"give minions in your hand \+(\d+)\s*/\s*\+(\d+)");
			if (handBuff.Success)
				return AdjustTask(EntityType.HAND, int.Parse(handBuff.Groups[1].Value), int.Parse(handBuff.Groups[2].Value));
			Match handAttack = Regex.Match(value, @"give (?:all )?minions in your hand \+(\d+) attack");
			if (handAttack.Success)
				return AdjustTask(EntityType.HAND, int.Parse(handAttack.Groups[1].Value), 0);
			Match handHealth = Regex.Match(value, @"give (?:all )?minions in your hand \+(\d+) health");
			if (handHealth.Success)
				return AdjustTask(EntityType.HAND, 0, int.Parse(handHealth.Groups[1].Value));
			Match singleHandBuff = Regex.Match(value, @"give a minion in your hand \+(\d+)\s*/\s*\+(\d+)");
			if (singleHandBuff.Success)
				return RandomHandBuff(int.Parse(singleHandBuff.Groups[1].Value), int.Parse(singleHandBuff.Groups[2].Value));
			Match handDeckBuff = Regex.Match(value, @"give all minions in your hand and deck \+(\d+)\s*/\s*\+(\d+)");
			if (handDeckBuff.Success)
				return ComplexTask.Create(
					AdjustTask(EntityType.HAND, int.Parse(handDeckBuff.Groups[1].Value), int.Parse(handDeckBuff.Groups[2].Value)),
					AdjustTask(EntityType.DECK, int.Parse(handDeckBuff.Groups[1].Value), int.Parse(handDeckBuff.Groups[2].Value)));
			Match damaged = Regex.Match(value, @"give another friendly damaged minion \+(\d+)\s*/\s*\+(\d+)");
			if (damaged.Success)
				return RandomDamagedBuff(int.Parse(damaged.Groups[1].Value), int.Parse(damaged.Groups[2].Value));

			if (value.Contains("give both players a random spell"))
				return GiveRandomSpellToBothPlayers();

			if (value.Contains("transform into a random 5-cost minion"))
				return TransformIntoRandomCostMinion(5);

			Match drawMinion = Regex.Match(value, @"draw a minion that costs \((\d+)\) or more");
			if (drawMinion.Success)
				return ComplexTask.DrawFromDeck(1, new SelfCondition(p =>
					p.Card.Type == CardType.MINION && p.Cost >= int.Parse(drawMinion.Groups[1].Value)));
			if (value.Contains("draw your highest cost minion"))
				return DrawHighestCostMinion();

			Match randomCostMinion = Regex.Match(value, @"summon a random (\d+)-cost minion");
			if (randomCostMinion.Success)
				return ComplexTask.Create(new RandomMinionTask(GameTag.COST, int.Parse(randomCostMinion.Groups[1].Value)), new SummonTask());
			Match randomCostMinions = Regex.Match(value, @"summon (?:two|2) random (\d+)-cost minions");
			if (randomCostMinions.Success)
				return ComplexTask.Create(new RandomMinionTask(GameTag.COST, int.Parse(randomCostMinions.Groups[1].Value), 2),
						new SummonTask(removeFromStack: true, amount: 2));
			Match tauntCostMinion = Regex.Match(value, @"summon a random taunt minion that costs \((\d+)\) or more");
			if (tauntCostMinion.Success)
				return ComplexTask.Create(new RandomMinionTask(GameTag.TAUNT, int.Parse(tauntCostMinion.Groups[1].Value), 1, RelaSign.GEQ), new SummonTask());
			Match deathrattleCostMinion = Regex.Match(value, @"summon a random (\d+)-cost deathrattle minion");
			if (deathrattleCostMinion.Success)
				return ComplexTask.Create(new RandomMinionTask(GameTag.DEATHRATTLE, int.Parse(deathrattleCostMinion.Groups[1].Value)), new SummonTask());

			Match castCost = Regex.Match(value, @"cast a random (\d+)-cost spell");
			if (castCost.Success)
				return new CastRandomSpellTask(card => card.Cost == int.Parse(castCost.Groups[1].Value));
			if (value.Contains("add 2 random mage spells to your hand"))
				return ComplexTask.Repeat(ComplexTask.AddRandomMageSpellToHand, 2);
			if (value.Contains("cast 'fan of knives'"))
				return new CastRandomSpellTask(card => card.Id == "CORE_EX1_129" || card.Id == "EX1_129" || card.Id == "VAN_EX1_129");

			// Fixed tokens with an existing native CardDef are safe to reuse.  Do
			// not manufacture a 6/6 or otherwise approximate a missing token.
			if (sourceId == "AV_337" && value.Contains("summon two")) return new SummonTask("AV_337t", 2, SummonSide.DEATHRATTLE);
			if (sourceId == "EDR_492" && value.Contains("summon three")) return new SummonTask("EDR_492t", 3);
			if (sourceId == "TLC_237" && value.Contains("summon four")) return new SummonTask("TLC_237t", 4, SummonSide.DEATHRATTLE);

			return null;
		}

		private static ISimpleTask SummonToken(string id, string name, int cost, int attack, int health,
			Race race, GameTag? keyword = null, int keywordValue = 0, int amount = 1,
			Race additionalRace = Race.INVALID)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (controller.BoardZone.IsFull)
					return;
				Card card = ExactToken(id, name, cost, attack, health, race, keyword, keywordValue, additionalRace);
				for (int i = 0; i < amount && !controller.BoardZone.IsFull; i++)
				{
					Minion minion = Entity.FromCard(controller, card, new EntityData
					{
						{ GameTag.ZONE, (int)Zone.PLAY },
						{ GameTag.CREATOR, source.Id },
						{ GameTag.DISPLAYED_CREATOR, source.Id }
					}) as Minion;
					if (minion == null)
						return;
					Generic.SummonBlock.Invoke(game, minion, -1, source);
				}
			});
		}

		private static ISimpleTask SummonTokenWithNativeFallback(string nativeId, string id, string name,
			int cost, int attack, int health, Race race)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (controller.BoardZone.IsFull)
					return;
				Card card = SafeCard(nativeId) ?? ExactToken(id, name, cost, attack, health, race);
				Minion minion = Entity.FromCard(controller, card, new EntityData
				{
					{ GameTag.ZONE, (int)Zone.PLAY },
					{ GameTag.CREATOR, source.Id },
					{ GameTag.DISPLAYED_CREATOR, source.Id }
				}) as Minion;
				if (minion != null)
					Generic.SummonBlock.Invoke(game, minion, -1, source);
			});
		}

		private static Card ExactToken(string id, string name, int cost, int attack, int health,
			Race race, GameTag? keyword = null, int keywordValue = 0,
			Race additionalRace = Race.INVALID)
		{
			var tags = new List<Tag>
			{
				new Tag(GameTag.CARDNAME, name),
				new Tag(GameTag.CARDTYPE, (int)CardType.MINION),
				new Tag(GameTag.CLASS, (int)CardClass.NEUTRAL),
				new Tag(GameTag.COST, cost),
				new Tag(GameTag.ATK, attack),
				new Tag(GameTag.HEALTH, health)
			};
			if (race != Race.INVALID)
				tags.Add(new Tag(GameTag.CARDRACE, (int)race));
			if (keyword.HasValue)
				tags.Add(new Tag(keyword.Value, keywordValue));
			var card = new Card(id, -Math.Abs(id.GetHashCode()), tags.ToArray(),
				new Dictionary<PlayReq, int>(), new string[0], new Tag[0]);
			if (additionalRace != Race.INVALID)
				card.AddRace(additionalRace);
			return card;
		}

		private static Card ExactWeapon(string id, string name, int attack, int durability)
		{
			return new Card(id, -Math.Abs(id.GetHashCode()), new[]
			{
				new Tag(GameTag.CARDNAME, name),
				new Tag(GameTag.CARDTYPE, (int)CardType.WEAPON),
				new Tag(GameTag.CLASS, (int)CardClass.NEUTRAL),
				new Tag(GameTag.COST, 0),
				new Tag(GameTag.ATK, attack),
				new Tag(GameTag.DURABILITY, durability)
			}, new Dictionary<PlayReq, int>(), new string[0], new Tag[0]);
		}

		private static ISimpleTask DelayedSummonCopy()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (!(source is IPlayable playable))
					return;
				new Trigger(TriggerType.TURN_END)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					TriggerActivation = TriggerActivation.PLAY,
					RemoveAfterTriggered = true,
					SingleTask = new SummonCopyTask(EntityType.SOURCE, side: SummonSide.RIGHT)
				}.Activate(playable, asAncillary: true);
			});
		}

		private static ISimpleTask SummonDragonWithSourceStats(string sourceId)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (controller.BoardZone.IsFull || !(source is ICharacter character))
					return;
				Card card = ExactToken("C72_" + sourceId + "_dynamic_dragon", "Dragon", 0,
					character.AttackDamage, Math.Max(1, character.Health), Race.DRAGON);
				Minion minion = Entity.FromCard(controller, card, new EntityData
				{
					{ GameTag.ZONE, (int)Zone.PLAY },
					{ GameTag.CREATOR, source.Id },
					{ GameTag.DISPLAYED_CREATOR, source.Id }
				}) as Minion;
				if (minion != null)
					Generic.SummonBlock.Invoke(game, minion, -1, source);
			});
		}

		private static ISimpleTask SummonCopyThatDiesOnDamage()
		{
			return ComplexTask.Create(
				new SummonCopyTask(EntityType.SOURCE, addToStack: true),
				new CustomTask((game, controller, source, target, stack) =>
				{
					Minion copy = stack?.Playables?.OfType<Minion>().LastOrDefault();
					if (copy == null)
						return;
					new Trigger(TriggerType.TAKE_DAMAGE)
					{
						TriggerSource = TriggerSource.SELF,
						TriggerActivation = TriggerActivation.PLAY,
						RemoveAfterTriggered = true,
						SingleTask = new DestroyTask(EntityType.SOURCE)
					}.Activate(copy, asAncillary: true);
				}));
		}

		private static ISimpleTask RandomToHand(Func<Card, bool> filter, int reduction = 0)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				Card[] pool = (game.FormatType == FormatType.FT_STANDARD ? Cards.AllStandard : Cards.AllWild)
					.Where(card => card.Collectible && filter(card)).ToArray();
				if (pool.Length == 0 || controller.HandZone.IsFull)
					return;
				Card card = pool[game.Random.Next(pool.Length)];
				IPlayable entity = Entity.FromCard(controller, card,
					new EntityData
					{
						{ GameTag.CREATOR, source.Id },
						{ GameTag.DISPLAYED_CREATOR, source.Id }
					});
				Generic.AddHandPhase.Invoke(controller, entity);
				if (reduction > 0)
					Effects.ReduceCost(reduction).ApplyTo(entity);
				game.OnRandomHappened(pool.Length > 1);
			});
		}

		private static ISimpleTask RandomToHandTwice(Func<Card, bool> first, Func<Card, bool> second)
		{
			return ComplexTask.Create(RandomToHand(first), RandomToHand(second));
		}

		private static ISimpleTask DiscoverToTopOfDeck(int reduction)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (!(source is IPlayable playable))
					return;
				Card[] choices = EmeraldDreamMechanics.DiscoverChoices(game, controller,
					card => card.Type == CardType.SPELL);
				if (choices.Length == 0)
					return;
				Generic.CreateChoiceCards.Invoke(controller, playable, null, ChoiceType.GENERAL,
					ChoiceAction.HAND, choices, new CustomTask((g, c, s, selected, selectedStack) =>
					{
						if (!(selected is IPlayable card) || card.Zone != c.HandZone)
							return;
						if (reduction > 0)
							Effects.ReduceCost(reduction).ApplyTo(card);
						c.HandZone.Remove(card);
						c.DeckZone.Add(card, 0);
					}));
			});
		}

		private static ISimpleTask DiscoverWithDarkGift(Func<Card, bool> filter)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (!(source is IPlayable playable))
					return;
				Card[] choices = EmeraldDreamMechanics.DiscoverChoices(game, controller, filter);
				EmeraldDreamMechanics.DiscoverWithDarkGift(game, controller, playable, choices);
			});
		}

		private static ISimpleTask DiscoverRemainingManaCost()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (!(source is IPlayable playable))
					return;
				int cost = controller.RemainingMana;
				Card[] choices = EmeraldDreamMechanics.DiscoverChoices(game, controller,
					card => card.Cost == cost);
				if (choices.Length > 0)
					Generic.CreateChoiceCards.Invoke(controller, playable, null, ChoiceType.GENERAL,
						ChoiceAction.HAND, choices, null);
			});
		}

		private static ISimpleTask ReduceRightMostHandCard(int reduction)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				IPlayable card = controller.HandZone.LastOrDefault();
				if (card != null)
					Effects.ReduceCost(reduction).ApplyTo(card);
			});
		}

		private static ISimpleTask TemporaryHeroAttack(int amount)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (controller.Hero != null)
					Effects.Attack_N(amount).ApplyTo(controller.Hero, true);
			});
		}

		private static ISimpleTask BuffHandMinionsAndWeapons(int attack)
		{
			return BuffHandMinions(attack, 0, card => card.Type == CardType.MINION || card.Type == CardType.WEAPON);
		}

		private static ISimpleTask BuffSpellDamageInHandAndDeck(int amount)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				IEnumerable<IPlayable> cards = controller.HandZone.Cast<IPlayable>()
					.Concat(controller.DeckZone.Cast<IPlayable>());
				foreach (IPlayable card in cards.Where(p => p.Card.Type == CardType.SPELL))
					card[GameTag.SPELLPOWER] = card[GameTag.SPELLPOWER] + amount;
			});
		}

		private static ISimpleTask EquipExactSword()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				Card card = ExactWeapon("C72_" + source.Id + "_sword", "Sword", 2, 2);
				Weapon weapon = Entity.FromCard(controller, card, new EntityData
				{
					{ GameTag.CREATOR, source.Id },
					{ GameTag.DISPLAYED_CREATOR, source.Id }
				}) as Weapon;
				if (weapon != null)
					controller.Hero.AddWeapon(weapon);
			});
		}

		private static ISimpleTask BuffHandMinions(int attack, int health, Func<Card, bool> filter)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				foreach (IPlayable card in controller.HandZone.ToArray().Where(p => filter(p.Card)))
				{
					if (card is ICharacter character)
					{
						if (attack != 0) Effects.Attack_N(attack).ApplyTo(character);
						if (health != 0) Effects.Health_N(health).ApplyTo(character);
					}
					else if (card.Card.Type == CardType.WEAPON && attack != 0)
						Effects.Attack_N(attack).ApplyTo(card);
				}
			});
		}

		private static ISimpleTask BuffTopDeckMinions(int count, int attack, int health)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				foreach (IPlayable card in controller.DeckZone.Reverse().Take(count).Where(p => p.Card.Type == CardType.MINION))
				{
					if (attack != 0) Effects.Attack_N(attack).ApplyTo(card);
					if (health != 0) Effects.Health_N(health).ApplyTo(card);
				}
			});
		}

		private static ISimpleTask ReduceHand(int reduction, Func<Card, bool> filter)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				foreach (IPlayable card in controller.HandZone.Where(p => filter(p.Card)).ToArray())
					Effects.ReduceCost(reduction).ApplyTo(card);
			});
		}

		private static ISimpleTask ReduceRandomHand(int reduction, Func<Card, bool> filter)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				IPlayable[] cards = controller.HandZone.Where(p => filter(p.Card)).ToArray();
				if (cards.Length == 0) return;
				Effects.ReduceCost(reduction).ApplyTo(cards[game.Random.Next(cards.Length)]);
				game.OnRandomHappened(cards.Length > 1);
			});
		}

		private static ISimpleTask SetEnemyMinionsToOne()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				foreach (Minion minion in controller.Opponent.BoardZone.ToArray())
				{
					Effects.SetAttack(1).ApplyTo(minion);
					Effects.SetMaxHealth(1).ApplyTo(minion);
				}
			});
		}

		private static ISimpleTask BuffLowAttackOtherMinions()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				foreach (Minion minion in controller.BoardZone.Where(m => m != source && m.AttackDamage <= 2).ToArray())
				{
					Effects.Attack_N(1).ApplyTo(minion);
					Effects.Health_N(1).ApplyTo(minion);
					minion.HasTaunt = true;
				}
			});
		}

		private static ISimpleTask BuffDifferentMinionTypes()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (!(source is IPlayable playable))
					return;
				foreach (Minion minion in controller.BoardZone.Where(m => m != source).ToArray())
				{
					if (!EmeraldDreamMechanics.Shares(playable.Card, minion.Card))
					{
						Effects.Attack_N(1).ApplyTo(minion);
						Effects.Health_N(1).ApplyTo(minion);
					}
				}
			});
		}

		private static ISimpleTask FillOpponentBoard(int cost)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				Card[] pool = (game.FormatType == FormatType.FT_STANDARD ? Cards.AllStandard : Cards.AllWild)
					.Where(card => card.Collectible && card.Type == CardType.MINION && card.Cost == cost).ToArray();
				while (pool.Length > 0 && !controller.Opponent.BoardZone.IsFull)
				{
					Card card = pool[game.Random.Next(pool.Length)];
					Minion minion = Entity.FromCard(controller.Opponent, card,
						new EntityData
						{
							{ GameTag.CREATOR, source.Id },
							{ GameTag.DISPLAYED_CREATOR, source.Id }
						}) as Minion;
					Generic.SummonBlock.Invoke(game, minion, -1, source);
				}
				if (pool.Length > 1) game.OnRandomHappened(true);
			});
		}

		private static ISimpleTask SummonManaWorth(int mana, Race race)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				IEnumerable<Card> format = game.FormatType == FormatType.FT_STANDARD ? Cards.AllStandard : Cards.AllWild;
				int remaining = mana;
				while (remaining > 0 && !controller.BoardZone.IsFull)
				{
					Card[] pool = format.Where(card => card.Collectible && card.Type == CardType.MINION &&
						card.IsRace(race) && card.Cost > 0 && card.Cost <= remaining).ToArray();
					if (pool.Length == 0)
						break;
					Card card = pool[game.Random.Next(pool.Length)];
					Minion minion = Entity.FromCard(controller, card,
						new EntityData
						{
							{ GameTag.CREATOR, source.Id },
							{ GameTag.DISPLAYED_CREATOR, source.Id }
						}) as Minion;
					if (minion == null)
						break;
					Generic.SummonBlock.Invoke(game, minion, -1, source);
					remaining -= card.Cost;
				}
				game.OnRandomHappened(true);
			});
		}

		private static readonly string[] AnimalCompanions = { "NEW1_032", "NEW1_033", "NEW1_034" };

		private static ISimpleTask RandomAnimalCompanion()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				Card[] pool = AnimalCompanions.Select(SafeCard).Where(card => card != null).ToArray();
				if (pool.Length == 0 || controller.BoardZone.IsFull) return;
				Card card = pool[game.Random.Next(pool.Length)];
				Minion minion = Entity.FromCard(controller, card,
					new EntityData
					{
						{ GameTag.CREATOR, source.Id },
						{ GameTag.DISPLAYED_CREATOR, source.Id }
					}) as Minion;
				if (minion != null) Generic.SummonBlock.Invoke(game, minion, -1, source);
				game.OnRandomHappened(pool.Length > 1);
			});
		}

		private static ISimpleTask AnimalCompanionChoice()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (!(source is IPlayable playable)) return;
				Card[] choices = AnimalCompanions.Select(SafeCard).Where(card => card != null).ToArray();
				if (choices.Length > 0)
					Generic.CreateChoiceCards.Invoke(controller, playable, null, ChoiceType.GENERAL,
						ChoiceAction.SUMMON, choices, null);
			});
		}

		private static ISimpleTask RandomTemporaryTwice(Func<Card, bool> filter)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				Card[] pool = (game.FormatType == FormatType.FT_STANDARD ? Cards.AllStandard : Cards.AllWild)
					.Where(card => card.Collectible && filter(card)).ToArray();
				for (int i = 0; i < 2 && !controller.HandZone.IsFull && pool.Length > 0; i++)
				{
					Card card = pool[game.Random.Next(pool.Length)];
					IPlayable entity = Entity.FromCard(controller, card, new EntityData
					{
						{ GameTag.CREATOR, source.Id },
						{ GameTag.DISPLAYED_CREATOR, source.Id }
					});
					Generic.AddHandPhase.Invoke(controller, entity);
					EmeraldDreamMechanics.MakeTemporary(game, source, entity);
				}
				if (pool.Length > 1) game.OnRandomHappened(true);
			});
		}

		private static ISimpleTask RandomDamage(int amount, EntityType type, bool random)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				IList<IPlayable> candidates = IncludeTask.GetEntities(type, in controller, source, target, stack?.Playables);
				if (candidates.Count == 0) return;
				IPlayable chosen = candidates[game.Random.Next(candidates.Count)];
				Generic.DamageCharFunc.Invoke(source as IPlayable, chosen as ICharacter, amount, false);
				game.OnRandomHappened(candidates.Count > 1);
			});
		}

		private static ISimpleTask RandomDestroy(EntityType type)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				IList<IPlayable> candidates = IncludeTask.GetEntities(type, in controller, source, target, stack?.Playables);
				if (candidates.Count == 0) return;
				candidates[game.Random.Next(candidates.Count)].Destroy();
				game.OnRandomHappened(candidates.Count > 1);
			});
		}

		private static ISimpleTask AdjustTask(EntityType type, int attack, int health)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				foreach (IPlayable playable in IncludeTask.GetEntities(type, in controller, source, target, stack?.Playables))
				{
					if (playable is ICharacter character)
					{
						if (attack != 0) Effects.Attack_N(attack).ApplyTo(character);
						if (health != 0) Effects.Health_N(health).ApplyTo(character);
					}
				}
			});
		}

		private static ISimpleTask RandomDamagedBuff(int attack, int health)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				IPlayable[] candidates = controller.BoardZone
					.Where(minion => minion != source && minion.Health < minion.BaseHealth && !minion.IsDead)
					.Cast<IPlayable>().ToArray();
				if (candidates.Length == 0) return;
				ICharacter chosen = candidates[game.Random.Next(candidates.Length)] as ICharacter;
				if (attack != 0) Effects.Attack_N(attack).ApplyTo(chosen);
				if (health != 0) Effects.Health_N(health).ApplyTo(chosen);
				game.OnRandomHappened(candidates.Length > 1);
			});
		}

		private static ISimpleTask RandomHandBuff(int attack, int health)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				IPlayable[] candidates = controller.HandZone
					.Where(card => card.Card.Type == CardType.MINION)
					.Cast<IPlayable>().ToArray();
				if (candidates.Length == 0) return;
				ICharacter chosen = candidates[game.Random.Next(candidates.Length)] as ICharacter;
				if (chosen == null) return;
				if (attack != 0) Effects.Attack_N(attack).ApplyTo(chosen);
				if (health != 0) Effects.Health_N(health).ApplyTo(chosen);
				game.OnRandomHappened(candidates.Length > 1);
			});
		}

		private static ISimpleTask DrawCostSpells(params int[] costs)
		{
			return ComplexTask.Create(costs.Select(cost =>
				ComplexTask.DrawFromDeck(1, SelfCondition.IsSpell, SelfCondition.IsCost(cost))).ToArray());
		}

		private static ISimpleTask DrawEqualToSourceAttack()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				int count = (source as ICharacter)?.AttackDamage ?? 0;
				for (int i = 0; i < count && controller.DeckZone.Count > 0; i++)
					Generic.Draw(controller, controller.DeckZone[0]);
			});
		}

		private static ISimpleTask DrawUntilHandSize(int size)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				while (controller.HandZone.Count < size && controller.DeckZone.Count > 0)
					if (Generic.Draw(controller, controller.DeckZone[0]) == null) // nothing is drawn once a hero is dying
						break;
			});
		}

		private static ISimpleTask GiveRandomSpellToBothPlayers()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				AddRandomCardToHand(game, controller, source, card => card.Type == CardType.SPELL);
				AddRandomCardToHand(game, controller.Opponent, source, card => card.Type == CardType.SPELL);
			});
		}

		private static void AddRandomCardToHand(Game game, Controller controller, IEntity source,
			Func<Card, bool> filter)
		{
			if (controller.HandZone.IsFull)
				return;
			Card[] pool = (game.FormatType == FormatType.FT_STANDARD ? Cards.AllStandard : Cards.AllWild)
				.Where(card => card.Collectible && filter(card)).ToArray();
			if (pool.Length == 0)
				return;
			Card card = pool[game.Random.Next(pool.Length)];
			IPlayable entity = Entity.FromCard(controller, card, new EntityData
			{
				{ GameTag.CREATOR, source.Id },
				{ GameTag.DISPLAYED_CREATOR, source.Id }
			});
			Generic.AddHandPhase.Invoke(controller, entity);
			game.OnRandomHappened(pool.Length > 1);
		}

		private static ISimpleTask AddCardToHand(string id)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				Card card = SafeCard(id);
				if (card == null) return;
				Generic.AddHandPhase.Invoke(controller, Entity.FromCard(controller, card,
					new EntityData
					{
						{ GameTag.CREATOR, source.Id },
						{ GameTag.DISPLAYED_CREATOR, source.Id }
					}));
			});
		}

		private static ISimpleTask TransformIntoRandomCostMinion(int cost)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (!(source is IPlayable playable) ||
					!Cards.CostMinionCards(game.FormatType).TryGetValue(cost, out IReadOnlyList<Card> cards) ||
					cards.Count == 0)
					return;
				Card replacement = cards[game.Random.Next(cards.Count)];
				Generic.ChangeEntityBlock.Invoke(playable.Controller, playable, replacement, true);
				game.OnRandomHappened(cards.Count > 1);
			});
		}

		private static ISimpleTask DoubleStat(GameTag tag)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (!(source is ICharacter character)) return;
				int amount = tag == GameTag.ATK ? character.AttackDamage : character.Health;
				if (tag == GameTag.ATK) Effects.Attack_N(amount).ApplyTo(character);
				else Effects.Health_N(amount).ApplyTo(character);
			});
		}

		private static ISimpleTask AdjacentBuff(int attack, int health)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (!(source is Minion self)) return;
				Minion[] board = controller.BoardZone.GetAll().ToArray();
				int index = Array.IndexOf(board, self);
				if (index < 0) return;
				for (int i = Math.Max(0, index - 1); i <= Math.Min(board.Length - 1, index + 1); i++)
				{
					if (i == index) continue;
					if (attack != 0) Effects.Attack_N(attack).ApplyTo(board[i]);
					if (health != 0) Effects.Health_N(health).ApplyTo(board[i]);
				}
			});
		}

		private static ISimpleTask DrawHighestCostMinion()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				IPlayable highest = controller.DeckZone
					.Where(card => card.Card.Type == CardType.MINION)
					.OrderByDescending(card => card.Cost)
					.FirstOrDefault();
				if (highest != null) Generic.Draw(controller, highest);
			});
		}

		private static ISimpleTask RandomAttack(EntityType defenders)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (!(source is ICharacter attacker) || attacker.ToBeDestroyed) return;
				IList<IPlayable> candidates = IncludeTask.GetEntities(defenders, in controller, source, target, stack?.Playables);
				ICharacter[] valid = candidates.OfType<ICharacter>().Where(character => !character.ToBeDestroyed).ToArray();
				if (valid.Length == 0) return;
				ICharacter defender = valid[game.Random.Next(valid.Length)];
				if (defender.Card.Untouchable) return;
				EventMetaData saved = game.CurrentEventData;
				Generic.AttackBlock.Invoke(attacker.Controller, attacker, defender, true, false);
				game.CurrentEventData = saved;
				game.OnRandomHappened(valid.Length > 1);
			});
		}

		private static ISimpleTask RandomAttackMany(EntityType defenders, int amount)
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (!(source is ICharacter attacker) || attacker.ToBeDestroyed)
					return;
				List<ICharacter> candidates = IncludeTask.GetEntities(defenders, in controller, source, target, stack?.Playables)
					.OfType<ICharacter>().Where(character => !character.ToBeDestroyed).ToList();
				for (int i = 0; i < amount && candidates.Count > 0 && !attacker.ToBeDestroyed; i++)
				{
					int index = game.Random.Next(candidates.Count);
					ICharacter defender = candidates[index];
					candidates.RemoveAt(index);
					if (!defender.Card.Untouchable)
						Generic.AttackBlock.Invoke(attacker.Controller, attacker, defender, true, false);
				}
				game.OnRandomHappened(true);
			});
		}

		private static ISimpleTask SpendCorpsesForReborn()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (controller.TrySpendCorpses(3))
					new SetGameTagTask(GameTag.REBORN, 1, EntityType.SOURCE)
						.Process(game, controller, source, target, stack);
			});
		}

		private static ISimpleTask CopyLowestCostBeast()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				IPlayable beast = controller.HandZone
					.Where(card => card.Card.Type == CardType.MINION && card.Card.IsRace(Race.BEAST))
					.OrderBy(card => card.Cost).FirstOrDefault();
				if (beast != null && !controller.HandZone.IsFull)
					Generic.Copy(in controller, source, beast, Zone.HAND);
			});
		}

		private static ISimpleTask ForceEnemyAttacks()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (!(source is ICharacter attacker)) return;
				EventMetaData saved = game.CurrentEventData;
				try
				{
					foreach (Minion enemy in controller.Opponent.BoardZone.GetAll().ToList())
					{
						if (attacker.ToBeDestroyed || attacker.Health <= 0) break;
						if (enemy.ToBeDestroyed || enemy.IsFrozen || enemy.CantAttack || enemy.Zone?.Type != Zone.PLAY) continue;
						Generic.AttackBlock.Invoke(controller.Opponent, enemy, attacker, true, false);
					}
				}
				finally { game.CurrentEventData = saved; }
			});
		}

		private static ISimpleTask GiveHeroSourceAttack()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (source is ICharacter character)
					Effects.Attack_N(character.AttackDamage).ApplyTo(controller.Hero, true);
			});
		}

		private static ISimpleTask RefreshMana(int amount)
		{
			return new CustomTask((game, controller, source, target, stack) =>
				controller.UsedMana = Math.Max(0, controller.UsedMana - amount));
		}

		private static ISimpleTask RefreshManaBySourceAttack()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				int amount = (source as ICharacter)?.AttackDamage ?? 0;
				controller.UsedMana = Math.Max(0, controller.UsedMana - amount);
			});
		}

		private static ISimpleTask GiveSourceAttackToRandomFriendly()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				if (!(source is ICharacter character)) return;
				IPlayable[] candidates = controller.BoardZone
					.Where(minion => minion != source && !minion.IsDead)
					.Cast<IPlayable>().ToArray();
				if (candidates.Length == 0) return;
				ICharacter chosen = candidates[game.Random.Next(candidates.Length)] as ICharacter;
				if (chosen == null) return;
				Effects.Attack_N(character.AttackDamage).ApplyTo(chosen);
				game.OnRandomHappened(candidates.Length > 1);
			});
		}

		private static ISimpleTask CthunAbilityChoice()
		{
			return new CustomTask((game, controller, source, target, stack) =>
			{
				IPlayable playable = source as IPlayable;
				if (playable == null) return;
				string[] ids = OldGodCardsGen.AbilityIds("BE_013");
				Card[] choices = ids.Select(SafeCard).Where(card => card != null).ToArray();
				if (choices.Length != 4) return;
				Generic.CreateChoiceCards.Invoke(controller, playable, null, ChoiceType.GENERAL, ChoiceAction.STACK,
					choices, new CustomTask((choiceGame, choiceController, choiceSource, selected, selectedStack) =>
					{
						IPlayable selectedCard = selected as IPlayable;
						if (selectedCard == null) return;
						Card ability = selectedCard.Card;
						ISimpleTask task = ability?.Power?.PowerTask;
						if (task == null || !(choiceSource is IPlayable owner)) return;
						choiceGame.TaskQueue.Enqueue(in task, choiceController, owner, null);
					}));
			});
		}

		private static Card SafeCard(string id)
		{
			try { return Cards.FromId(id); }
			catch (KeyNotFoundException) { return null; }
		}

		private static bool IsTriggerText(string text) =>
			Has(text, "after ") || Has(text, "whenever ") || Has(text, "at the start") ||
			Has(text, "at the end") || Has(text, "when ") || Has(text, "frenzy");

		private static string Clean(string text)
		{
			string value = text ?? string.Empty;
			value = Regex.Replace(value, "<[^>]+>", string.Empty);
			value = value.Replace("[x]", string.Empty).Replace("_", " ");
			int proxy = value.IndexOf("~GAMEPLAY_", StringComparison.OrdinalIgnoreCase);
			if (proxy >= 0) value = value.Substring(0, proxy);
			return Regex.Replace(value, @"\s+", " ").Trim();
		}

		private static bool Has(string value, string needle) =>
			value?.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;

		private static bool HasEvent(string value, string eventName)
		{
			if (string.IsNullOrEmpty(value)) return false;
			string compact = value.Replace(" ", string.Empty);
			return compact.IndexOf(eventName + ":", StringComparison.OrdinalIgnoreCase) >= 0 ||
				compact.IndexOf(eventName + "and", StringComparison.OrdinalIgnoreCase) >= 0 ||
				compact.IndexOf("and" + eventName, StringComparison.OrdinalIgnoreCase) >= 0;
		}
	}
}
