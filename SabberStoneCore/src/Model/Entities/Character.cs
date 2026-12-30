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
using System.Text;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Tasks;

namespace SabberStoneCore.Model.Entities
{
	/// <summary>
	/// Represents an entity in game which behaves as an actor. 
	/// The actions it can perform, as well as actions it undergoes,
	/// are defined by this interface.
	/// 
	/// The properties defined by this type are non complex, they have a
	/// very superficial meaning.
	/// </summary>
	public partial interface ICharacter : IPlayable
	{
		/// <summary>
		/// Indicates if this character can continue performing actions.
		/// </summary>
		bool IsDead { get; }

		/// <summary>
		/// Indicates if this character has the possibility to attack.
		/// </summary>
		bool CanAttack { get; }

		/// <summary>
		/// Contains a sequence of valid targets, also Characters, which
		/// can be attacked.
		/// </summary>
		IEnumerable<ICharacter> ValidAttackTargets { get; }

		/// <summary>
		/// Indicates if the provided target is attackable.
		/// 
		/// A quick solution would be to test if there are no taunt minions
		/// present and the target is not immune.
		/// </summary>
		/// <param name="target"></param>
		/// <returns></returns>
		bool IsValidAttackTarget(ICharacter target);

		/// <summary>
		/// This character takes damage from a certain other entity.
		/// </summary>
		/// <param name="source"></param>
		/// <param name="damage"></param>
		/// <returns></returns>
		int TakeDamage(IPlayable source, int damage);

		/// <summary>
		/// This character gets healed by a certain other entity.
		/// </summary>
		/// <param name="source"></param>
		/// <param name="heal"></param>
		void TakeHeal(IPlayable source, int heal);

		/// <summary>
		/// This character receives a heal for it's maximum health.
		/// </summary>
		/// <param name="source"></param>
		void TakeFullHeal(IPlayable source);

		/// <summary>
		/// This character receives a specified amount of armor.
		/// </summary>
		/// <param name="source"></param>
		/// <param name="armor"></param>
		void GainArmor(IPlayable source, int armor);

		event TriggerManager.TriggerHandler AfterAttackTrigger;
		void OnAfterAttackTrigger();

		bool HasAnyValidAttackTargets { get; }
	}

	/// <summary>
	/// Base implementation of ICharacter.
	/// <seealso cref="ICharacter"/>
	/// <seealso cref="Playable"/>
	/// </summary>
	public abstract partial class Character : Playable, ICharacter
	{
		private IPlayable _armorGainSource;
		public event TriggerManager.TriggerHandler PreDamageTrigger;
		public event TriggerManager.TriggerHandler TakeDamageTrigger;
		public event TriggerManager.TriggerHandler AfterAttackTrigger;

		/// <summary>
		/// Build a new character from the provided data.
		/// </summary>
		/// <param name="controller">Owner of the character; not specifically limited to players.</param>
		/// <param name="card">The card which this character embodies.</param>
		/// <param name="tags">Properties of this entity.</param>
		/// <param name="id">Integral id of this entity. </param>
		protected Character(in Controller controller, in Card card, in IDictionary<GameTag, int> tags, in int id)
			: base(in controller, in card, in tags, in id)
		{

		}

		/// <summary>
		/// A copy constructor. This constructor is only used to the inherited copy constructors.
		/// </summary>
		/// <param name="controller">The target <see cref="T:SabberStoneCore.Model.Entities.Controller" /> instance.</param>
		/// <param name="character">The source <see cref="T:SabberStoneCore.Model.Entities.Character`1" />.</param>
		protected Character(in Controller controller, in Character character) : base(in controller, character)
		{
			character.CopyInternalAttributes(this);
		}

		/// <summary>
		/// Moves the triggers that listen to <paramref name="replaced"/> to this character: "your hero" is now this one.
		/// </summary>
		internal void TakeOverTriggers(Character replaced)
		{
			PreDamageTrigger += replaced.PreDamageTrigger;
			TakeDamageTrigger += replaced.TakeDamageTrigger;
			AfterAttackTrigger += replaced.AfterAttackTrigger;
			replaced.PreDamageTrigger = null;
			replaced.TakeDamageTrigger = null;
			replaced.AfterAttackTrigger = null;
		}

		/// <summary>
		/// Character is dead or destroyed.
		/// </summary>
		public bool IsDead => Health <= 0 || ToBeDestroyed;

		internal const GameTag HonorablyKilled = (GameTag)115002;

		public override int this[GameTag t]
		{
			get
			{
				switch (t)
				{
					case GameTag.ATK:
						return AttackDamage;
					case GameTag.HEALTH:
						return BaseHealth;
					case GameTag.DAMAGE:
						return Damage;
					case GameTag.STEALTH:
						return HasStealth ? 1 : 0;
					case GameTag.IMMUNE:
						return IsImmune ? 1 : 0;
					case GameTag.TAUNT:
						return HasTaunt ? 1 : 0;
					case GameTag.CANT_BE_TARGETED_BY_SPELLS:
					case GameTag.CANT_BE_TARGETED_BY_HERO_POWERS:
						return CantBeTargetedBySpells ? 1 : 0;
					case GameTag.NUM_ATTACKS_THIS_TURN:
						return _numAttackThisTurn;
					default:
						return base[t];
				}
			}
			set
			{
				switch (t)
				{
					case GameTag.ATK:
						AttackDamage = value;
						return;
					case GameTag.HEALTH:
						BaseHealth = value;
						return;
					case GameTag.DAMAGE:
						Damage = value;
						return;
					case GameTag.STEALTH:
						HasStealth = value > 0;
						return;
					case GameTag.IMMUNE:
						IsImmune = value > 0;
						return;
					case GameTag.TAUNT:
						HasTaunt = value > 0;
						return;
					case GameTag.CANT_BE_TARGETED_BY_SPELLS:
					case GameTag.CANT_BE_TARGETED_BY_HERO_POWERS:
						CantBeTargetedBySpells = value > 0;
						return;
					case GameTag.NUM_ATTACKS_THIS_TURN:
						_numAttackThisTurn = value;
						return;
					default:
						base[t] = value;
						return;
				}
			}
		}

		/// <summary>
		/// Character can attack.
		/// </summary>
		public virtual bool CanAttack => !IsExhausted && !IsFrozen && HasAnyValidAttackTargets && !CantAttack;

		/// <summary>
		/// Indicates if the provided character can be attacked by this character.
		/// </summary>
		/// <param name="target"></param>
		/// <returns></returns>
		public virtual bool IsValidAttackTarget(ICharacter target)
		{
			// got target but isn't contained in valid targets
			if (!ValidAttackTargets.Contains(target))
			{
				Game.Log(LogLevel.WARNING, BlockType.ACTION, "Character", !Game.Logging? "":$"{this} has an invalid target {target}.");
				return false;
			}

			if (target is Hero)
			{
				if (CantAttackHeroes || (this is Minion m && m.AttackableByRush))
				{
					Game.Log(LogLevel.WARNING, BlockType.ACTION, "Character", !Game.Logging ? "" : $"Can't attack Heroes!");
					return false;
				}
			}

			return true;
		}

		/// <summary>
		/// Returns a sequence of characters which are attackable.
		/// </summary>
		public IEnumerable<ICharacter> ValidAttackTargets
		{
			get
			{
				bool tauntFlag = false;
				// Kayn Sunfury (BT_187) — friendly attacks ignore Taunt.
				bool ignoreTaunt = SabberStoneCore.CardSets.Standard.DeathwardenCardsGen.IgnoresTaunt(Controller);
				var allTargets = new List<ICharacter>(4);
				var allTargetsTaunt = new List<ICharacter>(2);
				foreach (Minion minion in Controller.Opponent.BoardZone.GetAll())
				{
					if (!minion.HasStealth && !minion.IsImmune)
					{
						if (minion.HasTaunt && !ignoreTaunt)
						{
							allTargetsTaunt.Add(minion);
							tauntFlag = true;
							continue;
						}
						if (!tauntFlag)
							allTargets.Add(minion);
					}
				}
				if (tauntFlag)
					return allTargetsTaunt;

				Hero opHero = Controller.Opponent.Hero;

				if (!(this is Minion m && m.AttackableByRush) && !CantAttackHeroes && !opHero.IsImmune && !opHero.HasStealth)
					allTargets.Add(opHero);

				return allTargets;
			}
		}

		public bool HasAnyValidAttackTargets
		{
			get
			{
				var span = Controller.Opponent.BoardZone.GetSpan();
				for (int i = 0; i < span.Length; i++)
				{
					if (!(span[i].HasStealth || span[i].IsImmune))
						return true;
				}

				bool isOpHeroValidPlayTarget =
					!Controller.Opponent.Hero.HasStealth && !Controller.Opponent.Hero.IsImmune;

				if (isOpHeroValidPlayTarget && !CantAttackHeroes && !(this is Minion m && m.AttackableByRush))
					return true; // Op Hero is a valid attack target

				return false;
			}
		}

		/// <summary>
		/// Inflict damage onto this character.
		/// The actual amount still needs to be determined by the current
		/// state of the game. eg: The presence of immunity effects can cause
		/// the damage to be ignored.
		/// </summary>
		/// <param name="source"></param>
		/// <param name="damage"></param>
		/// <returns></returns>
		public int TakeDamage(IPlayable source, int damage)
			=> TakeDamage(source, damage, false);

		internal int TakeDamage(IPlayable source, int damage, bool deferLifesteal)
		{
			Game game = Game;
			if (game.DamageEventDepth >= Game.MaxNestedDamageEvents)
			{
				game.Log(LogLevel.WARNING, BlockType.ACTION, "TakeDamage",
					!game.Logging ? "" : $"More than {Game.MaxNestedDamageEvents} nested damage events: the damage chain is stopped.");
				return 0;
			}
			game.DamageEventDepth++;
			try
			{
				return TakeDamageCore(source, damage, deferLifesteal);
			}
			finally
			{
				game.DamageEventDepth--;
			}
		}

		private int TakeDamageCore(IPlayable source, int damage, bool deferLifesteal)
		{
			Game game = Game;
			var hero = this as Hero;
			var minion = this as Minion;
			bool fatigue = hero != null && this == source;
			if (fatigue) hero.Fatigue = damage;
			if (hero != null && source?.Controller.Opponent == Controller &&
				source.Controller[Actions.Generic.ShudderblockActiveTag] == source.Id)
				return 0;
			if (hero != null)
			{
				if (CardSets.Standard.CoreMechanics.ReplaceDamage(hero, source, damage)) return 0;
				damage = CardSets.Standard.CoreMechanics.LimitDamage(hero, damage);
				if (damage > 0 && hero.Weapon?.Card.Id == "AV_146")
					damage = 1 + (damage - 1) / 2;
			}

			if (minion != null && minion.Zone.Type != Enums.Zone.PLAY)
				return 0;

			// Snapjaw Shellfighter takes damage instead of an adjacent minion;
			// Animated Armor caps every hit on its hero to 1 before armor.
			if (minion != null && source != null &&
				CardSets.Standard.LegacyStubsCardsGen.AdjacentShellfighter(minion) is Minion shell)
				return shell.TakeDamage(source, damage, deferLifesteal);
			if (hero != null && damage > 1 && this != source &&
				CardSets.Standard.LegacyStubsCardsGen.HasAnimatedArmor(hero.Controller))
				damage = 1;
			// Blightborn Tamsin (SW_091t5): damage taken on the owner's turn hits the opponent's hero instead.
			if (hero != null && CardSets.Standard.EmeraldDreamMechanics.RedirectsDamage(hero))
				return hero.Controller.Opponent.Hero.TakeDamage(source, damage, deferLifesteal);
			// Aranna, Thrill Seeker (VAC_501): damage to the hero on its owner's turn goes to a random enemy.
			if (hero != null && damage > 0 &&
				CardSets.Standard.TouristMechanics.ArannaRedirect(hero) is Character redirected)
				return redirected.TakeDamage(source, damage, deferLifesteal);

			if (damage > 0 && CardSets.Standard.CataclysmMechanics.ImmuneTo(source, this))
				return 0;
			if (damage > 0)
				damage = CardSets.Standard.AstralAutomatonCardsGen.ModifyDamage(source, this, damage);
			if (CardSets.Standard.VikingCardsGen.ReplaceNatureDamage(source, this, damage))
				return 0;

			if (damage > 0 && (minion != null && minion.HasDivineShield || hero != null && hero[GameTag.DIVINE_SHIELD] > 0))
			{
				game.Log(LogLevel.INFO, BlockType.ACTION, "Character", !game.Logging? "":$"{this} divine shield absorbed incoming damage.");
				// Toreth the Unbreaking (EDR_258) — friendly Divine Shields take three hits to break.
				if (minion != null && CardSets.Standard.DeathwardenCardsGen.ShieldHolds(minion))
					return 0;
				if (minion != null) minion.HasDivineShield = false;
				else hero[GameTag.DIVINE_SHIELD] = 0;
				return 0;
			}

			int armor = hero?.Armor ?? 0;

			int amount = hero == null ? damage : armor < damage ? damage - armor : 0;

			// Damage event is created
			// Collect all the tasks and sort them by order of play
			// Death phase and aura update are not emerge here

			// place event related data
			game.TaskQueue.StartEvent();
			EventMetaData temp = game.CurrentEventData;
			game.CurrentEventData = new EventMetaData(source, this, amount, deferLifesteal);

			// added pre damage
			if (_history)
				PreDamage = amount;

			// Predamage triggers (e.g. Ice Block)
			if (PreDamageTrigger != null)
			{
				PreDamageTrigger.Invoke(this);
				game.ProcessTasks();
				amount = game.CurrentEventData.EventNumber;
				if (amount == 0 && armor == 0)
				{
					if (_history)
						PreDamage = 0;

					game.TaskQueue.EndEvent();
					game.CurrentEventData = temp;
					return 0;
				}
			}
			if (IsImmune)
			{
				game.TaskQueue.EndEvent();
				game.CurrentEventData = temp;

				game.Log(LogLevel.INFO, BlockType.ACTION, "Character", !game.Logging ? "" : $"{this} is immune.");
				if (_history)
					PreDamage = 0;
				return 0;
			}

			amount = Actions.TitanMechanics.DamageLimit(minion, amount);
			if (amount > 1 && minion?.Card.Id == "YOP_035" && !minion.IsSilenced)
				amount = 1;

			// reset predamage
			if (_history)
				PreDamage = 0;

			// remove armor first from hero ....
			if (armor > 0)
				hero.Armor = armor < damage ? 0 : armor - damage;

			// final damage is beeing accumulated
			int healthBeforeDamage = Health;
			bool honorableKill = amount > 0 && amount == healthBeforeDamage &&
				source?.Controller == game.CurrentPlayer && source.Controller != Controller;
			if (honorableKill && minion != null && !minion.ToBeDestroyed)
				minion[HonorablyKilled] = 1;

			Damage += amount;
			if (this is Minion killed && amount > 0 && healthBeforeDamage > 0 && Health <= 0)
			{
				this[CardSets.Standard.FacelessReplicatorCardsGen.KillingSource] = source.Id;
				CardSets.Standard.AttackVictimsCardsGen.RecordKill(source, killed);
			}

			game.Log(LogLevel.INFO, BlockType.ACTION, "Character", !game.Logging? "":$"{this} took damage for {amount}({damage}). {(fatigue ? "(fatigue)" : "")}");

			//LastAffectedBy = source.Id;	TODO

			// on-damage triggers
			TakeDamageTrigger?.Invoke(this);
			game.TriggerManager.OnDamageTrigger(this);
			game.TriggerManager.OnDealDamageTrigger(source);

			IPlayable honorableKillSource = source is Hero sourceHero && sourceHero.Weapon != null
				? sourceHero.Weapon
				: source;
			if (honorableKill)
			{
				game.TriggerManager.OnHonorableKillTrigger(honorableKillSource);
			}

			// Check if the source is Overkill
			if (source.HasOverkill && source.Controller == game.CurrentPlayer && Health < 0)
			{
				game.Log(LogLevel.VERBOSE, BlockType.TRIGGER, "TakeDamage", !_logging ? "" : $"{source}' Overkill is triggered.");

				ISimpleTask task = source is Hero h ? h.Weapon.Card.Power.OverkillTask : source.Card.Power.OverkillTask;
				game.TaskQueue.Enqueue(task, source.Controller, source, null);
			}

			game.ProcessTasks();
			game.TaskQueue.EndEvent();
			game.CurrentEventData = temp;

			int actualDamageDealt = hero != null ? amount + (armor > 0 ? Math.Min(armor, damage) : 0) : amount;
			if (actualDamageDealt > 0 &&
				(source is Minion freezer && freezer.Freeze ||
				 source is Hero freezingHero && !fatigue && freezingHero.Weapon?.Card.Freeze == true))
				IsFrozen = true;

			// Poisonous: If source has Poisonous and target is a minion, and damage dealt > 0
			if (this is Minion targetMinion && !targetMinion.ToBeDestroyed && actualDamageDealt > 0)
			{
				bool isPoisonous = false;
				if (source is Minion m)
					isPoisonous = m.Poisonous;
				else if (source is Hero h)
					isPoisonous = h.Weapon != null && h.Weapon.Poisonous;
				else if (source is Weapon w)
					isPoisonous = w.Poisonous;
				else if (source != null)
					isPoisonous = source.Card.Poisonous || source[GameTag.POISONOUS] > 0 ||
						(source is Spell && (source.Controller.AppliedEnchantments?.Exists(e => e.Card.Id == "TSC_946e") == true ||
						 source.Controller.BoardZone.Any(m => m.Card.Id == "SCH_539" && !m.IsSilenced && !m.IsDead)));

				if (isPoisonous)
				{
					if (targetMinion.Health > 0)
						CardSets.Standard.AttackVictimsCardsGen.RecordKill(source, targetMinion);
					game.Log(LogLevel.VERBOSE, BlockType.ACTION, "TakeDamage", !game.Logging ? "" : $"poisonous source {source} has destroyed target {this}.");
					targetMinion.Destroy();
					targetMinion[CardSets.Standard.FacelessReplicatorCardsGen.KillingSource] = source.Id;
				}
			}

			// Check if the source is lifesteal
			if (!deferLifesteal && source.HasLifeSteal && !_lifestealChecker && actualDamageDealt > 0)
				Actions.Generic.ApplyLifesteal(source, actualDamageDealt);

			if (actualDamageDealt > 0)
				CardSets.Standard.CounterAndCopyMechanics.OnCharacterDamaged(this);

			if (hero != null)
			{
				hero.DamageTakenThisTurn += actualDamageDealt;
				CardSets.Standard.OpeningCardsGen.RecordEnemyHeroDamage(hero, source, actualDamageDealt);
				if (actualDamageDealt > 0)
					hero.LastDamagedOnTurn = Game.Turn;
				CardSets.Standard.CardEventCounters.OnHeroDamaged(hero, actualDamageDealt, amount);
					CardSets.Standard.PerilsMechanicsCardsGen.OnHeroDamaged(hero.Controller);
				CardSets.Standard.HistoryAndCostCardsGen.OnHeroDamaged(hero, amount);
			}

			if (source.Card.Type == CardType.HERO_POWER)
				source.Controller.NumHeroPowerDamageThisGame += actualDamageDealt;

			CardSets.Standard.CataclysmMechanics.OnDamageDealt(source, actualDamageDealt);
			CardSets.Standard.MinotaurenMechanics.OnDamageDealt(source, actualDamageDealt);

			return actualDamageDealt;
		}

		/// <summary>
		/// Heal up all taken damage.
		/// </summary>
		/// <param name="source"></param>
		public void TakeFullHeal(IPlayable source)
		{
			TakeHeal(source, Damage);
		}

		/// <summary>
		/// Heal a specified amount of health.
		/// </summary>
		/// <param name="source"></param>
		/// <param name="heal"></param>
		public void TakeHeal(IPlayable source, int heal) => HealAndGetOverheal(source, heal);

		internal int HealAndGetOverheal(IPlayable source, int heal)
		{
			if (heal <= 0)
				return 0;
			if (this is Hero && this[GameTag.CANT_BE_HEALED] > 0)
				return 0;
			heal += source.Controller[CardSets.Standard.LightOfTheNewMoonCardsGen.HealingBonus];

			if (source is Spell || source is HeroPower)
			{
				GameTag multiplier = source is HeroPower ? GameTag.HERO_POWER_DOUBLE : GameTag.SPELL_HEALING_DOUBLE;
				heal *= (int) Math.Pow(2, source.Controller.ControllerAuraEffects[multiplier]);
			}
			if (source is Spell && source.Controller.Hero?.Weapon?.Card.Id == "TIME_890t")   // Atiesh the Greatstaff
				heal *= 2;

			if (source.Controller.ControllerAuraEffects[GameTag.ALL_HEALING_DOUBLE] > 0)
				heal *= (int) Math.Pow(2, source.Controller.ControllerAuraEffects[GameTag.ALL_HEALING_DOUBLE]);

			if (CardSets.Standard.SpellMechanics.InvertsHealing(source, canConsume: !_lifestealChecker) ||
				source.Controller.RestoreToDamage)
			{
				if (_lifestealChecker)
					return 0;

				_lifestealChecker = true;
				try { TakeDamage(source, heal, deferLifesteal: true); }
				finally { _lifestealChecker = false; }
				CardSets.Standard.LocationMechanics.OnHealTurnedToDamage(source.Controller);
				return 0;
			}
			if (CardSets.Standard.AuraCardsGen.BlocksHealing(this))
				return 0;
			int amount = Math.Min(Damage, heal);
			int overheal = heal - amount;
			if (amount > 0 && this is Hero healedHero)
				CardSets.Standard.CardEventCounters.OnHeroHealthChanged(healedHero);
			if (amount > 0 && Game.Logging)
				Game.Log(LogLevel.INFO, BlockType.ACTION, "Character", $"{this} took healing for {amount}.");
			Damage -= amount;
			CardSets.Standard.LightsteedCardsGen.OnHealing(source, this);
			source.Controller.RecordHealingThisTurn(amount);
			if (amount > 0) source.Controller.AmountHealedThisGame += amount;

			Game.TaskQueue.StartEvent();
			EventMetaData temp = Game.CurrentEventData;
			if (amount > 0)
			{
				Game.CurrentEventData = new EventMetaData(source, this, amount);
				Game.TriggerManager.OnHealTrigger(this);
				Game.ProcessTasks();
			}
			if (overheal > 0)
			{
				Game.CurrentEventData = new EventMetaData(source, this, overheal);
				Game.TriggerManager.OnOverhealTrigger(this);
				Game.ProcessTasks();
			}
			Game.TaskQueue.EndEvent();
			Game.CurrentEventData = temp;

			if (this is Hero hero)
			{
				Controller.AmountHeroHealedThisTurn += amount;
				CardSets.Standard.WildBCardsGen.OnHeroHealthGained(hero, amount);
			}
			return Math.Max(0, overheal);
		}

		/// <summary>
		/// Gain the specified amount of armor.
		/// </summary>
		/// <param name="source"></param>
		/// <param name="armor"></param>
		public void GainArmor(IPlayable source, int armor)
		{
			if (this is Hero && source is HeroPower && source.Controller == Controller && armor > 0)
				armor += Controller[CardSets.Standard.LightOfTheNewMoonCardsGen.HeroPowerArmorBonus];
			Game.Log(LogLevel.INFO, BlockType.ACTION, "Character", !Game.Logging? "":$"{this} gaining armor for {armor}.");
			IPlayable previous = _armorGainSource;
			_armorGainSource = source;
			try { Armor += armor; }
			finally { _armorGainSource = previous; }
		}

		public void OnAfterAttackTrigger()
		{
			AfterAttackTrigger?.Invoke(this);
		}

		public override string Hash(params GameTag[] ignore)
		{
			var sb = new StringBuilder(base.Hash(ignore));
			sb.Append($"[A:{_modifiedATK}, ");
			sb.Append($"H:{_modifiedHealth}, ");
			sb.Append($"D:{_damage}]");
			if (this is Minion titan && titan.Card[GameTag.TITAN] > 0)
				sb.Append($"[Titan:{titan.TitanUsedAbilities},{titan.TitanEnteredPlayTurn}]");
			return sb.ToString();
		}
	}

	public partial interface ICharacter
	{
		/// <summary>
		/// The amount of damage this character can output.
		/// </summary>
		int AttackDamage { get; set; }

		/// <summary>
		/// The amount of damage taken during the evaluation of one phase.
		/// </summary>
		int Damage { get; set; }

		/// <summary>
		/// The amount of damage this character is about to take.
		/// </summary>
		int PreDamage { get; set; }

		/// <summary>
		/// The amount of health this character has remaing. This value is returned
		/// AFTER SUBTRACTING the pending damage for this entity.
		/// </summary>
		int Health { get; set; }

		/// <summary>
		/// The starting amount of health of this character.
		/// </summary>
		int BaseHealth { get; }

		/// <summary>
		/// This character is currently attacking another character.
		/// </summary>
		bool IsAttacking { get; set; }

		/// <summary>
		/// This character is currently defending against another character.
		/// </summary>
		bool IsDefending { get; set; }

		/// <summary>
		/// Amount of attacks this character has executed during this turn.
		/// </summary>
		int NumAttacksThisTurn { get; set; }

		/// <summary>
		/// Character is member of Race.
		/// Characters of Race.ALL.  IE Amalgam.IsRace(Race.MULROC/Race.DRAGON/...) => true
		/// </summary>
		bool IsRace(Race race);

		///// <summary>
		///// Character should exit combat.
		///// </summary>
		//bool ShouldExitCombat { get; set; }

		/// <summary>
		/// Character is frozen.
		/// </summary>
		bool IsFrozen { get; set; }

		/// <summary>
		/// Character is silenced.
		/// </summary>
		bool IsSilenced { get; set; }

		/// <summary>
		/// Character is immune.
		/// </summary>
		bool IsImmune { get; set; }

		/// <summary>
		/// Character has taunt.
		/// </summary>
		bool HasTaunt { get; set; }

		/// <summary>
		/// Character has windfury.
		/// </summary>
		bool HasWindfury { get; }

		/// <summary>
		/// Character has stealth.
		/// </summary>
		bool HasStealth { get; }

		/// <summary>
		/// Character can't be targeted by spells.
		/// </summary>
		bool CantBeTargetedBySpells { get; set; }

		/// <summary>
		/// Character can't be targeted by opponents.
		/// </summary>
		bool CantBeTargetedByOpponents { get; set; }

		/// <summary>
		/// Character can't be targeted by heropowers.
		/// </summary>
		bool CantBeTargetedByHeroPowers { get; }

	}

	public abstract partial class Character
	{
		private bool _lifestealChecker;

		internal int? _modifiedATK;
		internal int? _modifiedHealth;
		internal bool? _modifiedStealth;
		internal bool? _modifiedImmune;
		internal bool? _modifiedTaunt;
		internal bool? _modifiedCantBeTargetedBySpells;

		internal int _damage;
		internal int _numAttackThisTurn;

		internal void CopyInternalAttributes(in Character copy)
		{
			copy._modifiedATK = _modifiedATK;
			copy._modifiedHealth = _modifiedHealth;
			copy._damage = _damage;
			copy._numAttackThisTurn = _numAttackThisTurn;
			if (this is Minion from && copy is Minion to)
			{
				to.TitanUsedAbilities = from.TitanUsedAbilities;
				to.TitanEnteredPlayTurn = from.TitanEnteredPlayTurn;
			}
			copy._modifiedStealth = _modifiedStealth;
			copy._modifiedImmune = _modifiedImmune;
			copy._modifiedTaunt = _modifiedTaunt;
			copy._modifiedCantBeTargetedBySpells = _modifiedCantBeTargetedBySpells;
		}

#pragma warning disable CS1591 // Fehledes XML-Kommentar für öffentlich sichtbaren Typ oder Element

		public virtual int AttackDamage
		{
			get
			{
				int value = _modifiedATK ?? (_modifiedATK = Card.ATK).Value;
				if (Zone?.Type == Enums.Zone.HAND && Power?.HandStatBase != null)
					value += Power.HandStatBase(this) - Card.ATK;

				value += AuraEffects?.ATK ?? 0;

				return value < 0 ? 0 : value;
			}
			set
			{
				int previous = AttackDamage;
				if (_logging)
					Game.Log(LogLevel.DEBUG, BlockType.TRIGGER, "Entity", !Game.Logging ? "" : $"{this} set data {GameTag.ATK} to {value}");
				if (_history && value + (AuraEffects?.ATK ?? 0) != AttackDamage)
				{
					Game.PowerHistory.Add(PowerHistoryBuilder.TagChange(Id, GameTag.ATK, value));
					_data[GameTag.ATK] = value;
				}

				_modifiedATK = value;
				CardSets.Standard.ChaoticTendrilCardsGen.OnSaidanStatChanged(this, GameTag.ATK,
					AttackDamage - previous);
			}
		}

		public int BaseHealth
		{
			get
			{
				int value = _modifiedHealth ?? (_modifiedHealth = Card.Health).Value;
				if (Zone?.Type == Enums.Zone.HAND && Power?.HandStatBase != null)
					value += Power.HandStatBase(this) - Card.Health;

				return value + (AuraEffects?.Health ?? 0);
			}
			set
			{
				int previous = BaseHealth;
				var trackedHero = this as Hero;
				bool trackHealth = trackedHero != null && trackedHero.Controller?.Hero == trackedHero && trackedHero.Weapon?.Card.Id == "ETC_423" && Game.CurrentPlayer == trackedHero.Controller;
				int oldHealth = trackedHero != null ? Health : 0;
				if (_logging)
					Game.Log(LogLevel.DEBUG, BlockType.TRIGGER, "Entity", !Game.Logging ? "" : $"{this} set data {GameTag.HEALTH} to {value}");
				if (_history && value + (AuraEffects?.Health ?? 0) != AttackDamage)
				{
					Game.PowerHistory.Add(PowerHistoryBuilder.TagChange(Id, GameTag.HEALTH, value));
					_data[GameTag.HEALTH] = value;
				}

				_modifiedHealth = value;
				CardSets.Standard.ChaoticTendrilCardsGen.OnSaidanStatChanged(this, GameTag.HEALTH,
					BaseHealth - previous);
				if (trackHealth && Health != oldHealth)
					CardSets.Standard.LightOfTheNewMoonCardsGen.OnRipperHealthChange(trackedHero);
				if (trackedHero != null)
					CardSets.Standard.WildBCardsGen.OnHeroHealthGained(trackedHero, Health - oldHealth);
			}
		}

		public int Damage
		{
			get => _damage;
			set
			{
				// don't allow negative values
				if (value < 0)
					value = 0;
				else if (BaseHealth <= value)
					ToBeDestroyed = true;

				if (_logging)
					Game.Log(LogLevel.DEBUG, BlockType.TRIGGER, "Entity", !Game.Logging ? "" : $"{this} set data {GameTag.DAMAGE} to {value}");
				if (_history && value != _damage)
				{
					Game.PowerHistory.Add(PowerHistoryBuilder.TagChange(Id, GameTag.DAMAGE, value));
					_data[GameTag.DAMAGE] = value;
				}

				_damage = value;
			}
		}

		public int Health
		{
			get => BaseHealth - _damage;
			set
			{
				int previous = BaseHealth;
				var trackedHero = this as Hero;
				bool trackHealth = trackedHero != null && trackedHero.Controller?.Hero == trackedHero && trackedHero.Weapon?.Card.Id == "ETC_423" && Game.CurrentPlayer == trackedHero.Controller;
				int oldHealth = trackedHero != null ? Health : 0;
				if (value == 0)
				{
					ToBeDestroyed = true;
				}

				_modifiedHealth = value;
				_damage = 0;
				CardSets.Standard.ChaoticTendrilCardsGen.OnSaidanStatChanged(this, GameTag.HEALTH,
					BaseHealth - previous);
				if (trackHealth && Health != oldHealth)
					CardSets.Standard.LightOfTheNewMoonCardsGen.OnRipperHealthChange(trackedHero);
				if (trackedHero != null)
					CardSets.Standard.WildBCardsGen.OnHeroHealthGained(trackedHero, Health - oldHealth);

				if (_logging)
				{
					Game.Log(LogLevel.DEBUG, BlockType.TRIGGER, "Entity", !Game.Logging ? "" : $"{this} set data {GameTag.HEALTH} to {value}");
					Game.Log(LogLevel.DEBUG, BlockType.TRIGGER, "Entity", !Game.Logging ? "" : $"{this} set data {GameTag.DAMAGE} to {value}");
				}

				if (_history)
				{
					Game.PowerHistory.Add(PowerHistoryBuilder.TagChange(Id, GameTag.HEALTH, value));
					_data[GameTag.HEALTH] = value;
					Game.PowerHistory.Add(PowerHistoryBuilder.TagChange(Id, GameTag.DAMAGE, 0));
					_data[GameTag.DAMAGE] = 0;
				}
			}
		}

		public bool CantAttack
		{
			get
			{
				if (!_data.TryGetValue(GameTag.CANT_ATTACK, out int value))
					return Card.CantAttack;
				
				return value > 0;
			}
			set => this[GameTag.CANT_ATTACK] = value ? 1 : 0;
		}

		public virtual bool CantAttackHeroes
		{
			get
			{
				_data.TryGetValue(GameTag.CANNOT_ATTACK_HEROES, out int value);
				return value > 0;
			}
			set => this[GameTag.CANNOT_ATTACK_HEROES] = value ? 1 : 0;
		}

		public bool CantBeTargetedBySpells
		{
			get => CardSets.Standard.LoudTotemcarverCardsGen.OpponentTurnElusive(this) ||
			       (AuraEffects?.CantBeTargetedBySpells ?? false) ||
			       (_modifiedCantBeTargetedBySpells ??
			        (_modifiedCantBeTargetedBySpells = Card.CantBeTargetedBySpells).Value);
			set
			{
				_modifiedCantBeTargetedBySpells = value;
				if (_history)
				{
					base[GameTag.CANT_BE_TARGETED_BY_SPELLS] = value ? 1 : 0;
					base[GameTag.CANT_BE_TARGETED_BY_HERO_POWERS] = value ? 1 : 0;
				}
			}
		}

		public bool CantBeTargetedByHeroPowers
		{
			get => CantBeTargetedBySpells;
		}

		public int Armor
		{
			get
			{
				_data.TryGetValue(GameTag.ARMOR, out int value);
				return value;
			}
			set
			{
				int previous = Armor;
				if (value != previous && this is Hero)
					CardSets.Standard.CardEventCounters.OnArmorChanged(Controller);
				this[GameTag.ARMOR] = value;
				if (value > previous)
				{
					CardSets.Standard.ArmorCostMechanics.OnArmorGained(Controller);
					CardSets.Standard.ChaoticTendrilCardsGen.OnArmorGained(Controller, value - previous);
					CardSets.Standard.EngineCrewmateCardsGen.OnHeroArmorGained(Controller, value - previous);
					EventMetaData temp = Game.CurrentEventData;
					Game.CurrentEventData = new EventMetaData(_armorGainSource ?? this, this, value - previous);
					try { Game.TriggerManager.OnArmorTrigger(this); }
					finally { Game.CurrentEventData = temp; }
				}
			}
		}

		public int LastAffectedBy
		{
			get
			{
				_data.TryGetValue(GameTag.LAST_AFFECTED_BY, out int value);
				return value;
			}
			set { this[GameTag.LAST_AFFECTED_BY] = value; }
		}

		public bool CantBeTargetedByOpponents
		{
			get { return this[GameTag.CANT_BE_TARGETED_BY_OPPONENTS] == 1; }
			set { this[GameTag.CANT_BE_TARGETED_BY_OPPONENTS] = value ? 1 : 0; }
		}

		public bool IsAttacking
		{
			get { return this[GameTag.ATTACKING] == 1; }
			set { this[GameTag.ATTACKING] = value ? 1 : 0; }
		}

		public bool IsDefending
		{
			get { return this[GameTag.DEFENDING] == 1; }
			set { this[GameTag.DEFENDING] = value ? 1 : 0; }
		}

		public virtual bool IsImmune
		{
			get => _modifiedImmune == true;
			set
			{
				_modifiedImmune = value;
				base[GameTag.IMMUNE] = value ? 1 : 0;
			}
		}

		public bool IsFrozen
		{
			get
			{
				_data.TryGetValue(GameTag.FROZEN, out int value);
				return value == 1 || (this is Minion && AuraEffects?[GameTag.FROZEN] > 0);
			}
			set
			{
				if (value)
				{
					Game.TriggerManager.OnFreezeTrigger(this);
					base[GameTag.FROZEN] = 1;
				}
				else
				{
					base[GameTag.FROZEN] = 0;
				}
			}
		}

		public bool IsSilenced
		{
			get { return _data.ContainsKey(GameTag.SILENCED); }
			set { this[GameTag.SILENCED] = value ? 1 : 0; }
		}

		public bool HasTaunt
		{
			get => (AuraEffects?.Taunt ?? false) || (_modifiedTaunt ?? (_modifiedTaunt = Card.Taunt).Value);
			set
			{
				_modifiedTaunt = value;
				base[GameTag.TAUNT] = value ? 1 : 0;
			}
		}

		public abstract bool HasWindfury { get; set; }

		public bool HasStealth
		{
			get => (_modifiedStealth ?? (_modifiedStealth = Card.Stealth).Value) ||
				CardSets.Standard.AuraCardsGen.GrantsStealth(this) ||
				CardSets.Standard.FestivalACardsGen.FanGrantsStealth(this);
			set
			{
				_modifiedStealth = value;
				if (!value)
					CardSets.Standard.FestivalACardsGen.BreakFanStealth(this);
				base[GameTag.STEALTH] = value ? 1 : 0;
			}
		}

		public int NumAttacksThisTurn
		{
			get => _numAttackThisTurn;
			set
			{
				_numAttackThisTurn = value;
				if (_history)
					base[GameTag.NUM_ATTACKS_THIS_TURN] = value;
			}
		}

		public int PreDamage
		{
			get => _data[GameTag.PREDAMAGE];
			set => this[GameTag.PREDAMAGE] = value;
		}

		public bool IsRace(Race race) => Card.IsRace(race);

		public bool ShouldExitCombat
		{
			get { return this[GameTag.SHOULDEXITCOMBAT] == 1; }
			set { this[GameTag.SHOULDEXITCOMBAT] = value ? 1 : 0; }
		}
#pragma warning restore CS1591 // Fehledes XML-Kommentar für öffentlich sichtbaren Typ oder Element

	}
}
