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
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.Tasks.SimpleTasks
{
	public class MagneticTask : SimpleTask
	{
		public override TaskState Process(in Game game, in Controller controller, in IEntity source,
			in IPlayable target,
			in TaskStack stack = null)
		{
			var s = (Minion) source;

			if (s == null || !s.Card.Modular)
			{
				game.Log(LogLevel.ERROR, BlockType.POWER, "Magnetic", $"{source}'s not a Magnetic Minion");
				return TaskState.STOP;
			}

			// Killed before its battlecry (a trigger on the play): nothing to attach.
			if (s.Zone != s.Controller.BoardZone)
				return TaskState.STOP;

			Minion t;
			int pos = s.ZonePosition;
			if (pos < s.Zone.Count - 1)
				t = s.Controller.BoardZone[pos + 1];
			else if (s.Card.Id == "TTN_923")
			{
				GrantStealthUntilNextTurn(s);
				return TaskState.STOP;
			}
			else
				return TaskState.STOP;

			bool canMagnetize = !t.Untouchable && (t.IsRace(Race.MECHANICAL) ||
				(s.Card.Id == "DEEP_015" && t.IsRace(Race.UNDEAD)) ||
				(s.Card.Id == "TTN_087" && t.IsRace(Race.BEAST)));
			if (!canMagnetize)
			{
				if (s.Card.Id == "TTN_923")
					GrantStealthUntilNextTurn(s);
				return TaskState.STOP;
			}

			if (game.History)
				s[GameTag.TAG_SCRIPT_DATA_NUM_1] = t.Id;
			// X-21 Repairbot returns the Mechs Magnetized to it: the magnetized minion remembers its host.
			s[CardSets.Standard.UnfortunateSoulCardsGen.MagnetizedTo] = t.Id;

			string enchantmentId = MagneticEnchantmentId(s.Card.Id);
			if (enchantmentId != null)
				Generic.AddEnchantmentBlock(game, Cards.FromId(enchantmentId), s, t,
					s.AttackDamage - (s.AuraEffects?.ATK ?? 0),
					s.BaseHealth - (s.AuraEffects?.Health ?? 0), 0);

			if (s.Card.Id == "TTN_923")
				GrantStealthUntilNextTurn(t);

			// Aggregate triggers
			if (s.Power.Trigger != null)
			{
				if (t.ActivatedTrigger != null)
				{
					var aggregatedTrigger = new MultiTrigger(t.ActivatedTrigger, s.Power.Trigger);
					t.ActivatedTrigger.Remove();
					t.ActivatedTrigger = null;
					aggregatedTrigger.Activate(t);
				}
				else
				{
					s.Power.Trigger.Activate(t);
				}
			}

			// Tag 871 ??
			// Tag 1037 ??

			// Moves source to Setaside
			s.Controller.SetasideZone.Add(s.Zone.Remove(s));

			return TaskState.COMPLETE;
		}

		private static string MagneticEnchantmentId(string cardId)
		{
			string id = cardId == "TTN_730t" ? "TTN_730e2" :
				cardId.StartsWith("TTN_719t", System.StringComparison.Ordinal) ? cardId.Replace("TTN_719t", "TTN_719e") : cardId + "e";
			// Some Magnetic enchantments are numbered, e.g. TTN_700e1.
			if (Cards.All.Any(x => x.Id == id))
				return id;
			if (Cards.All.Any(x => x.Id == cardId + "e1"))
				return cardId + "e1";
			// A generated card (JAIL_EVENT_100t/BOT_700/2/0) keeps its origin in the id: SN1P-SN4P uses BOT_700e.
			foreach (string part in cardId.Split('/'))
			{
				if (Cards.All.Any(x => x.Id == part + "e"))
					return part + "e";
				if (Cards.All.Any(x => x.Id == part + "e1"))
					return part + "e1";
			}
			return null;
		}

		private static void GrantStealthUntilNextTurn(Minion minion)
		{
			Effects.StealthEff.ApplyTo(minion);
			var expireStealth = new Trigger(TriggerType.TURN_START)
			{
				SingleTask = new SetGameTagTask(GameTag.STEALTH, 0, EntityType.SOURCE),
				RemoveAfterTriggered = true
			};

			if (minion.ActivatedTrigger != null)
			{
				var aggregatedTrigger = new MultiTrigger(minion.ActivatedTrigger, expireStealth);
				minion.ActivatedTrigger.Remove();
				minion.ActivatedTrigger = null;
				aggregatedTrigger.Activate(minion);
			}
			else
				expireStealth.Activate(minion);
		}
	}
}

