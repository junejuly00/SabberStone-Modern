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
using SabberStoneCore.Enums;
using SabberStoneCore.Exceptions;
using SabberStoneCore.Model.Entities;
using System.Collections.Generic;

namespace SabberStoneCore.Model.Zones
{
	public class SecretZone : LimitedZone<Spell>
	{
		public const int SecretZoneMaxSize = 5;

		/// <summary>
		/// An unique field for Quest.
		/// Gets or sets the quest in this SecretZone.
		/// null means absence.
		/// </summary>
		public Spell Quest { get; set; }

		public SecretZone(Controller controller) : base(Zone.SECRET, SecretZoneMaxSize)
		{
			Game = controller.Game;
			Controller = controller;
		}

		private SecretZone(Controller c, SecretZone zone) : base(c, zone)
		{
			Quest = (Spell) zone.Quest?.Clone(c);
			if (Quest != null) Quest.Zone = this;
		}

		public override bool IsFull => _count + (Quest == null ? 0 : 1) >= SecretZoneMaxSize;

		/// <summary>The cards that count as Secrets: everything in the zone except Objectives (they have no SECRET tag).</summary>
		public int SecretCount
		{
			get
			{
				int n = 0;
				for (int i = 0; i < _count; i++)
					if (!_entities[i].Card.IsObjective && !_entities[i].Card.IsQuest)
						n++;
				return n;
			}
		}

		/// <summary>False when <see cref="Add"/> would refuse the spell: zone full, second quest, or duplicate secret.</summary>
		public bool CanAdd(Spell entity)
		{
			if (entity.IsObjective)
				return !IsFull;
			if (!(entity.IsSecret || entity.IsQuest || entity.IsSidequest))
				return true;
			return !IsFull
			       && !(entity.Card.IsQuest && Quest != null)
			       && !this.Any(p => p.Card.AssetId == entity.Card.AssetId);
		}

		public override void Add(Spell entity, int zonePosition = -1)
		{
			if (IsFull) throw new ZoneException("Secret/quest zone is full");
			if (entity.IsSecret && this.Any(p => p.Card.AssetId == entity.Card.AssetId))
				throw new ZoneException("This secret is already active");
			if (entity.IsSidequest && this.Any(p => p.Card.AssetId == entity.Card.AssetId))
				throw new ZoneException("This sidequest is already active");
			if (entity.Card.IsQuest)
			{
				if (Quest != null)
				{
					// Effects that begin several quests use ordinary zone slots for the
					// additional quests. Playing a second quest remains gated by CanAdd.
					if (Quest.Card.AssetId == entity.Card.AssetId || this.Any(quest => quest.Card.AssetId == entity.Card.AssetId))
						throw new ZoneException("This quest is already active");
					base.Add(entity, zonePosition);
					entity.OrderOfPlay = Game.NextOop;
					return;
				}

				Quest = entity;
				entity[GameTag.ZONE] = (int)Type;
				entity.Zone = this;

				Game.Log(LogLevel.DEBUG, BlockType.PLAY, "Zone", !Game.Logging ? "" : $"Quest {entity} has been added to zone '{Type}'.");

				entity.OrderOfPlay = Game.NextOop;

				return;
			}

			base.Add(entity, zonePosition);
			Game.Log(LogLevel.DEBUG, BlockType.PLAY, "Zone", !Game.Logging ? ""
				: $"Entity '{entity} ({entity.Card.Type})' has been added to zone '{Type}' in position '{entity.ZonePosition}'."); 

			entity.OrderOfPlay = Game.NextOop;
		}

		public override Spell Remove(Spell entity)
		{
			if (entity != Quest)
				return base.Remove(entity);

			Quest = null;
			entity.Zone = null;
			CardSets.Standard.CounterAndCopyMechanics.OnRemoved(entity, Type);
			entity.ActivatedTrigger?.Remove();
			// Promote an existing quest without removing it from the zone or
			// changing its trigger order. The legacy Quest property stays valid.
			for (int i = 0; i < _count; i++)
			{
				if (!_entities[i].Card.IsQuest) continue;
				Quest = _entities[i];
				Array.Copy(_entities, i + 1, _entities, i, _count - i - 1);
				_entities[--_count] = null;
				break;
			}
			return entity;
		}

		public override void ChangeEntity(Spell oldEntity, Spell newEntity)
		{
			int pos = Array.IndexOf(_entities, oldEntity, 0, _count);
			if (pos < 0) throw new ZoneException($"ChangeEntity: Can't find {oldEntity} in {this}.");
			_entities[pos] = newEntity;
			newEntity.Zone = this;
		}

		public override IEnumerator<Spell> GetEnumerator()
		{
			var entities = _entities;
			for (int i = 0; i < _count; i++)
				yield return entities[i];
			if (Quest != null)
				yield return Quest;
		}

		public SecretZone Clone(Controller c)
		{
			return new SecretZone(c, this);
		}
	}
}
