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
using SabberStoneCore.Triggers;
using M63 = SabberStoneCore.CardSets.Standard.GoldwingMinionsCardsGen;
using M64 = SabberStoneCore.CardSets.Standard.EmeraldDreamMechanics;
using M74 = SabberStoneCore.CardSets.Standard.StrangeEnergyMinionsCardsGen;
using M85 = SabberStoneCore.CardSets.Standard.BreakingOutMechanics;

namespace SabberStoneCore.CardSets.Standard
{
	internal static class AspectsEmbraceCardsGen
	{
		private const int Nature = 4;

		private static bool IsNatureSpell(Card card) =>
			card.Type == CardType.SPELL && card[GameTag.SPELL_SCHOOL] == Nature;

		private static bool HasOtherMinions(Controller controller, IEntity source) =>
			controller.BoardZone.Any(m => m != source && m.Card.Type == CardType.MINION && !m.Untouchable);

		private static void DrawMatching(Controller controller, Func<IPlayable, bool> filter)
		{
			IPlayable pick = M74.RandomOf(controller.Game, controller.DeckZone.Where(filter).ToArray());
			if (pick != null)
				Generic.Draw(controller, pick);
		}

		internal static void AddAll(IDictionary<string, CardDef> cards)
		{
			var target = new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } };
			cards["EDR_231"] = new CardDef(target, new Power
			{
				PowerTask = ComplexTask.Create(new HealTask(4, EntityType.TARGET), new DrawTask(), M64.ImbueTask())
			});
			cards["EDR_271"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.SPELL_CAST_RESOLVED)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					Condition = new SelfCondition(p => IsNatureSpell(p.Card)),
					SingleTask = new SummonTask("EDR_271t", SummonSide.RIGHT)
				}
			});
			cards["EDR_271t"] = new CardDef(new Power
			{
				DeathrattleTask = new CustomTask((g, c, s, t, st) =>
					M63.AddToHand(c, s, M63.RandomCard(g, IsNatureSpell)))
			});
			cards["EDR_518"] = new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(M64.ImbueTask(), new CustomTask((g, c, s, t, st) =>
				{
					IPlayable minion = M74.RandomOf(g, c.HandZone.Where(p => p.Card.Type == CardType.MINION).ToArray());
					if (minion != null)
						M85.ReduceCost(g, s, minion, 1);
				}))
			});
			cards["EDR_524"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (c.Opponent.DeckZone.IsFull)
						return;
					var friendlyIds = new HashSet<string>(c.HandZone.Select(p => p.Card.Id));
					IPlayable match = M74.RandomOf(g, c.Opponent.HandZone.Where(p => friendlyIds.Contains(p.Card.Id)).ToArray());
					if (match != null && Generic.RemoveFromZone(c.Opponent, match))
						Generic.ShuffleIntoDeck(c.Opponent, s, match);
				})
			});
			cards["EDR_873"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					Card[] pool = M63.FormatPool(g).Where(p => Cards.IsClassCard(p, CardClass.DRUID)).ToArray();
					if (pool.Length == 0)
						return;
					foreach (IPlayable neutral in c.DeckZone.Where(p => p.Card.Class == CardClass.NEUTRAL).ToArray())
						Generic.ChangeEntityBlock(c, neutral, M74.RandomOf(g, pool), true);
				})
			});
			cards["END_003"] = new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(new CustomTask((g, c, s, t, st) =>
					DrawMatching(c, p => p.Card.Type == CardType.MINION && p.Card.IsRace(Race.UNDEAD))), M64.ImbueTask(2))
			});

			cards["ETC_026"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (HasOtherMinions(c, s))
						return;
					DrawMatching(c, p => p.Card.Type == CardType.SPELL);
					DrawMatching(c, p => p.Card.Type == CardType.MINION);
					DrawMatching(c, p => p.Card.Type == CardType.WEAPON);
				})
			});
			cards["ETC_028"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (HasOtherMinions(c, s) || c.SecretZone.IsFull)
						return;
					Card[] secrets = M63.FormatPool(g).Where(p => p.IsSecret && Cards.IsClassCard(p, c.HeroClass)).ToArray();
					if (secrets.Length == 0)
						secrets = M63.FormatPool(g).Where(p => p.IsSecret && Cards.IsClassCard(p, CardClass.HUNTER)).ToArray();
					Card[] offers = M64.DiscoverChoices(g, c,
						p => !c.SecretZone.Any(secret => secret.Card.Id == p.Id), anyClass: true, pool: secrets);
					if (offers.Length > 0)
						Generic.CreateChoiceCards(c, s, null, ChoiceType.GENERAL, ChoiceAction.CAST, offers, null);
				})
			});
			cards["ETC_029"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (HasOtherMinions(c, s))
						return;
					Card amp = Cards.FromId("ETC_029t");
					M63.Summon(g, c, s, amp);
					M63.Summon(g, c, s, amp);
				})
			});
			cards["ETC_073"] = new CardDef(new Power
			{
				ComboTask = new CustomTask((g, c, s, t, st) =>
				{
					// PlayCard records the current play before resolving Combo.
					int count = c.PlayHistory.Count(e => e.SourceCard?[GameTag.COMBO] > 0) - 1;
					if (count > 0)
						Generic.AddEnchantmentBlock(g, Cards.FromId("ETC_073e"), (IPlayable)s, s, count);
				})
			});
			cards["ETC_073e"] = new CardDef(new Power
			{
				Enchant = new Enchant(Effects.AttackHealth_N(0)) { UseScriptTag = true }
			});
			cards["ETC_074"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					Card[] played = c.Opponent.PlayHistory.Where(e => e.SourceController == c.Opponent.PlayerId)
						.Select(e => e.SourceCard).Distinct().ToArray();
					Card[] offers = DiscoverTask.GetChoices(new[] { played }, 3, g.Random);
					if (offers.Length > 0)
					{
						g.OnRandomHappened(true);
						Generic.CreateChoiceCards(c, s, null, ChoiceType.GENERAL, ChoiceAction.HAND, offers, null);
					}
				})
			});
			cards["ETC_077"] = new CardDef(new Power
			{
				ComboTask = new CustomTask((g, c, s, t, st) =>
					M63.AddToHand(c, s, M63.RandomCard(g, p => p[GameTag.COMBO] > 0)))
			});
			cards["ETC_078"] = new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(new WeaponTask("ETC_078t2"), new WeaponTask("ETC_078t", opponent: true))
			});
			cards["ETC_078t"] = new CardDef();
			cards["ETC_082"] = new CardDef(target, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (!(t is ICharacter victim) || victim.ToBeDestroyed)
						return;
					Generic.DamageCharFunc((IPlayable)s, victim, 3, true);
					if (!victim.ToBeDestroyed)
						return;
					Minion demon = M74.RandomOf(g, c.DeckZone.OfType<Minion>()
						.Where(m => m.Card.Type == CardType.MINION && m.Card.IsRace(Race.DEMON)).ToArray());
					if (!c.BoardZone.IsFull && demon != null && Generic.RemoveFromZone(c, demon))
						Generic.SummonBlock(g, demon, -1, s);
				})
			});
			cards["ETC_087"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					c[GameTag.MAXRESOURCES] = 11;
					c[GameTag.MAXHANDSIZE] = 11;
					// Crystals above the new maximum are lost (the maximum can be 15 with Ysera, Emerald Aspect).
					if (c.BaseMana > 11)
					{
						c.BaseMana = 11;
						c.UsedMana = Math.Min(c.UsedMana, c.BaseMana);
					}
				})
			});
		}
	}
}
