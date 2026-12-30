#region copyright
// SabberStone, Hearthstone Simulator in C# .NET Core
// Copyright (C) 2017-2026 SabberStone Team, darkfriend77 & rnilva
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
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;

namespace SabberStoneCore.Tasks.SimpleTasks
{
	public class DredgeTask : SimpleTask
	{
		private readonly ISimpleTask _afterDredgeTask;
		private readonly bool _opponentDeck;

		public DredgeTask(ISimpleTask afterDredgeTask = null, bool opponentDeck = false)
		{
			_afterDredgeTask = afterDredgeTask;
			_opponentDeck = opponentDeck;
		}

		public override TaskState Process(in Game game, in Controller controller, in IEntity source,
			in IPlayable target, in TaskStack stack = null)
		{
			Controller targetController = _opponentDeck ? controller.Opponent : controller;
			List<int> choiceIds = BottomCards(targetController);
			if (choiceIds.Count == 0)
			{
				State = TaskState.COMPLETE;
				return State;
			}

			var choice = new Choice(controller)
			{
				ChoiceType = ChoiceType.GENERAL,
				ChoiceAction = ChoiceAction.DREDGE,
				Choices = choiceIds,
				DredgesOpponent = _opponentDeck,
				SourceId = source?.Id ?? controller.Id,
				AfterChooseTask = _afterDredgeTask
			};

			if (controller.Choice != null)
			{
				Choice next = controller.Choice;
				while (next.NextChoice != null)
					next = next.NextChoice;
				next.NextChoice = choice;
			}
			else
			{
				controller.Choice = choice;
			}

			State = TaskState.COMPLETE;
			return State;
		}

		/// <summary>The cards a Dredge offers: up to three from the bottom of the deck.</summary>
		internal static List<int> BottomCards(Controller owner)
		{
			DeckZone deck = owner.DeckZone;
			int count = Math.Min(3, deck.Count);
			var ids = new List<int>(count);
			for (int i = 0; i < count; i++)
				ids.Add(deck[i].Id);
			return ids;
		}
	}
}
