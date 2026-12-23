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
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Model.Zones
{
	public class BoardZone : PositioningZone<Minion>
	{
		private int _untouchableCount;
		private bool _hasUntouchables;
		private bool _isColossalSpawning;

		public List<AdjacentAura> AdjacentAuras = new List<AdjacentAura>();

		public BoardZone(Controller controller) : base(Zone.PLAY, Game.MAX_MINIONS_ON_BOARD)
		{
			Game = controller.Game;
			Controller = controller;
		}

		public int CountExceptUntouchables
		{
			get
			{
				SyncUntouchableCount();
				return _count - _untouchableCount;
			}
		}
		public bool HasUntouchables
		{
			get
			{
				SyncUntouchableCount();
				return _hasUntouchables;
			}
		}

		/// <summary>
		/// Slots held for a card that is being played: it always lands, so minions summoned while
		/// its cost is paid only get the remaining slots. Zero outside <see cref="Generic.PlayCardBlock"/>.
		/// </summary>
		internal int ReservedSlots { get; set; }

		public override int MaxSize => base.MaxSize - ReservedSlots;

		public override bool IsFull => _count >= MaxSize;

		public override void Add(Minion entity, int zonePosition = -1)
		{
			DormantMechanics.OnBoardAdded(entity);
			bool isDormant = entity[GameTag.DORMANT] > 0;
			if (isDormant && Auras.Count > 0)
			{
				Aura[] auras = Auras.ToArray();
				Auras.Clear();
				try
				{
					base.Add(entity, zonePosition);
				}
				finally
				{
					Auras.AddRange(auras);
				}
			}
			else
				base.Add(entity, zonePosition);

			CardSets.Standard.HandAndPlayCardsGen.RefreshDuke(entity);
			if (entity.Controller == Game.CurrentPlayer)
			{
				if (!entity.HasCharge)
				{
					if (entity.IsRush)
					{
						entity.AttackableByRush = true;
						Game.RushMinions.Add(entity.Id);
					}
					else
						entity.IsExhausted = true;
				}
			}

			TitanMechanics.OnBoardAdded(entity);
			OldGodMechanics.OnBoardAdded(entity);

			entity.OrderOfPlay = Game.NextOop;

			if (isDormant)
			{
				DormantMechanics.Suspend(entity);
				DormantMechanics.ActivateDormantTrigger(entity);
			}
			else
				ActivateAura(entity);

			for (int i = AdjacentAuras.Count - 1; i >= 0; i--)
				AdjacentAuras[i].BoardChanged = true;

			if (!isDormant)
				Game.TriggerManager.OnZoneTrigger(entity);

			SyncUntouchableCount();

		}

		internal static void InitialiseMinion(Minion entity)
		{
			if (entity.Game.CurrentPlayer != entity.Controller) return;
			if (entity.HasCharge) return;
			if (entity.IsRush)
			{
				entity.AttackableByRush = true;
				entity.Game.RushMinions.Add(entity.Id);
			}
			else
				entity.IsExhausted = true;
		}

		public override Minion Remove(Minion entity)
		{
			RemoveAura(entity);
			for (int i = 0; i < AdjacentAuras.Count; i++)
				AdjacentAuras[i].BoardChanged = true;
			DormantMechanics.OnBoardRemoved(entity);
			Minion removed = base.Remove(entity);
			TitanMechanics.OnWhirlwindRemoved(entity);
			SyncUntouchableCount();
			return removed;
		}

		public override void ChangeEntity(Minion oldEntity, Minion newEntity)
		{
			base.ChangeEntity(oldEntity, newEntity);
			TitanMechanics.OnWhirlwindRemoved(oldEntity);
			SyncUntouchableCount();
		}

		/// <summary>
		/// Replaces an entity in this zone to new entity and returns the old entity.
		/// The position of the new entity is the same position the old entity had.
		/// </summary>
		/// <param name="oldEntity">The entity to be replaced.</param>
		/// <param name="newEntity">The new entity.</param>
		/// <returns></returns>
		public void Replace(Minion oldEntity, Minion newEntity)
		{
			int pos = oldEntity.ZonePosition;

			// Remove old Entity
			RemoveAura(oldEntity);
			for (int i = 0; i < Auras.Count; i++)
				Auras[i].EntityRemoved(oldEntity);
			oldEntity.ActivatedTrigger?.Remove();
			DormantMechanics.OnBoardRemoved(oldEntity);
			oldEntity.ZonePosition = 0;
			oldEntity.Controller.SetasideZone.Add(oldEntity);

			// Add new Entity
			newEntity.OrderOfPlay = Game.NextOop;
			_entities[pos] = newEntity;
			if (newEntity.Game.History)
				newEntity[GameTag.ZONE] = (int)Type;
			newEntity.Zone = this;
			newEntity.ZonePosition = pos;
			DormantMechanics.OnBoardAdded(newEntity);
			bool isDormant = newEntity[GameTag.DORMANT] > 0;
			if (isDormant)
			{
				DormantMechanics.Suspend(newEntity);
				DormantMechanics.ActivateDormantTrigger(newEntity);
			}
			else
				ActivateAura(newEntity);
			SyncUntouchableCount();
			if (!isDormant)
				Auras.ForEach(a => a.EntityAdded(newEntity));
			AdjacentAuras.ForEach(a => a.BoardChanged = true);
			if (!newEntity.HasCharge)
			{
				if (newEntity.IsRush)
				{
					newEntity.AttackableByRush = true;
					Game.RushMinions.Add(newEntity.Id);
				}
				else
					newEntity.IsExhausted = true;
			}

			TitanMechanics.OnBoardAdded(newEntity);
			TitanMechanics.OnWhirlwindRemoved(oldEntity);
			OldGodMechanics.OnBoardAdded(newEntity);

			if (!_isColossalSpawning && newEntity.Card.HasColossal && newEntity.Card.ColossalAppendages.Count > 0)
			{
				_isColossalSpawning = true;
				try
				{
					SpawnColossalAppendages(newEntity);
				}
				finally
				{
					_isColossalSpawning = false;
				}
			}
		}

		internal void SpawnColossalAppendages(Minion colossalMinion)
		{
			if (colossalMinion == null || colossalMinion.Zone != this)
				return;
			if (colossalMinion.Card.Id == "CATA_550")
			{
				CardSets.Standard.CataclysmSpecialCardsGen.SpawnMagmaw(colossalMinion);
				return;
			}

			int rightOffset = 1;
			foreach (string limbId in colossalMinion.Card.ColossalAppendages)
			{
				if (IsFull || colossalMinion.Zone != this)
					break;

				Card limbCard = Cards.FromId(limbId);
				if (limbCard == null)
					continue;

				Minion limbMinion = (Minion)Entity.FromCard(Controller, limbCard,
					new EntityData { { GameTag.DISPLAYED_CREATOR, colossalMinion.Id } });
				CardSets.Standard.ColossalCardsGen.ScaleLimb(Controller, limbMinion);
				if (limbCard.ColossalLimbOnLeft)
				{
					Generic.SummonBlock.Invoke(Game, limbMinion, colossalMinion.ZonePosition, colossalMinion);
				}
				else
				{
					int targetPos = colossalMinion.ZonePosition + rightOffset;
					if (targetPos > Count)
						targetPos = Count;
					Generic.SummonBlock.Invoke(Game, limbMinion, targetPos, colossalMinion);
					rightOffset++;
				}
				CardSets.Standard.ColossalCardsGen.AfterLimbSummoned(Game, Controller, limbMinion);
			}
		}

		/// <summary>
		/// Activates a <see cref="Minion"/>'s <see cref="Triggers.Trigger"/> and <see cref="Aura"/> and
		/// applies it's Spell Power increment.
		/// </summary>
		/// <param name="entity"></param>
		public static void ActivateAura(Minion entity)
		{
			// A dormant copy can reach this common reactivation path during a
			// transform.  Its dormant trigger is installed separately by
			// DormantMechanics, so activating the ordinary power here would leave
			// a controller aura attached to an untouchable entity.  A repeated
			// callback must also not create a second ongoing effect, while a
			// missing trigger still needs to be installed by this common path.
			if (entity == null || entity.IsSilenced || entity[GameTag.DORMANT] > 0)
				return;
			bool dormantOnlyTrigger = DormantMechanics.HasDormantOnlyTrigger(entity.Card.Id);
			if (!dormantOnlyTrigger && entity.ActivatedTrigger == null)
				entity.Power?.Trigger?.Activate(entity);
			if (entity.OngoingEffect == null)
				entity.Power?.Aura?.Activate(entity);
			if (entity.AppliedEnchantments != null)
				foreach (Enchantment enchantment in entity.AppliedEnchantments)
					if (enchantment.ActivatedTrigger == null)
						enchantment.Power?.Trigger?.Activate(enchantment);
		}

		private static void RemoveAura(Minion entity)
		{
			entity.OngoingEffect?.Remove();
		}

		/// <summary>
		/// Gets all board minions except untouchables(dormant).
		/// </summary>
		/// <returns></returns>
		public override Minion[] GetAll()
		{
			return HasUntouchables ? GetAll(null) : base.GetAll();
		}

		/// <summary>
		/// Gets all board minions satisfying the given predicate except untouchables(dormant).
		/// </summary>
		/// <param name="predicate"></param>
		/// <returns></returns>
		public override Minion[] GetAll(Func<Minion, bool> predicate)
		{
			if (HasUntouchables)
			{
				if (predicate == null)
					predicate = p => !p.Untouchable;
				else
				{
					Func<Minion, bool> predicate1 = predicate;
					predicate = p => predicate1(p) && !p.Untouchable;
				}
			}
			return base.GetAll(predicate);
		}

		internal override void CopyTo(Array destination, int index)
		{
			if (HasUntouchables)
			{
				Array.Copy(GetAll(null), 0, destination, index, CountExceptUntouchables);
				return;
			}

			base.CopyTo(destination, index);
		}

		internal void DecrementUntouchablesCount()
		{
			SyncUntouchableCount();
		}

		private void SyncUntouchableCount()
		{
			int count = 0;
			for (int i = 0; i < _count; i++)
				if (_entities[i].Untouchable)
					count++;

			_untouchableCount = count;
			_hasUntouchables = count > 0;
		}

		internal Minion[] GetAllIncludingDormant() => base.GetAll();

		internal void OnDormantChanged(Minion entity, bool isDormant)
		{
			if (entity == null || entity.Zone != this)
				return;

			AdjacentAuras.ForEach(aura => aura.BoardChanged = true);
			if (isDormant)
			{
				SyncUntouchableCount();
				foreach (Aura aura in Auras)
					aura.DeApply(entity);
				DormantMechanics.Suspend(entity);
				DormantMechanics.ActivateDormantTrigger(entity);
				return;
			}

			SyncUntouchableCount();
			DormantMechanics.OnAwakened(entity);
			entity.IsExhausted = !entity.HasCharge && !entity.IsRush;
			if (TitanMechanics.IsTitan(entity) || OldGodMechanics.IsOldGod(entity))
			{
				entity.IsExhausted = false;
				entity.NumAttacksThisTurn = 0;
			}
			if (!entity.HasCharge && entity.IsRush)
			{
				entity.AttackableByRush = true;
				if (!Game.RushMinions.Contains(entity.Id))
					Game.RushMinions.Add(entity.Id);
			}
			ActivateAura(entity);
			Auras.ForEach(a => a.EntityAdded(entity));
			Game.TriggerManager.OnZoneTrigger(entity);
			AdjacentAuras.ForEach(aura => aura.BoardChanged = true);
		}

		public new void ForEach(Action<Minion> action)
		{
			foreach (Minion minion in GetAll())
				action(minion);
		}

		public void Stamp(BoardZone zone)
		{
			SyncUntouchableCount();
			zone._hasUntouchables = _hasUntouchables;
			zone._untouchableCount = _untouchableCount;
			zone._count = _count;

			Minion[] entities = _entities;
			Minion[] src = zone._entities;
			for (int i = 0; i < _count; ++i)
			{
				Minion copy = (Minion)entities[i].Clone(zone.Controller);
				copy.Zone = zone;
				src[i] = copy;
			}
		}
	}
}
