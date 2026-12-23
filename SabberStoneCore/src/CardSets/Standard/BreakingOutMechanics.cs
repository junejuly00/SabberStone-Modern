// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Standard
{
	/// <summary>shared helpers for Escape from Violet Hold.</summary>
	internal static class BreakingOutMechanics
	{
		/// <summary>Engine-only tag: the spell casts twice once (JAIL_123).</summary>
		internal const string BreakingOut = "JAIL_123e";
		/// <summary>Engine-only tag on an Imp-formant: the player it summons for when the opponent draws it.</summary>
		internal const GameTag ImpOwner = (GameTag)90160;
		/// <summary>Engine-only tag on Ancient Augur: the entity id of the secretly chosen card.</summary>
		internal const GameTag AugurChosen = (GameTag)90161;
		/// <summary>Engine-only controller tag: Captured Archmages that died this game (JAIL_974).</summary>
		internal const GameTag ArchmageDeaths = (GameTag)90162;

		internal static bool CastsTwice(Spell spell) =>
			spell.AppliedEnchantments != null && spell.AppliedEnchantments.Any(e => e.Card.Id == BreakingOut);

		internal static bool Alive(ICharacter ch) => ch != null && !ch.ToBeDestroyed && ch.Health > 0;

		internal static List<ICharacter> Enemies(Controller c) =>
			StrangeEnergyMinionsCardsGen.Row(c.Opponent).Where(m => !m.Untouchable && Alive(m))
				.Cast<ICharacter>().Append(c.Opponent.Hero).Where(Alive).ToList();

		internal static List<Minion> EnemyMinions(Controller c) =>
			StrangeEnergyMinionsCardsGen.Row(c.Opponent).Where(m => !m.Untouchable && Alive(m)).ToList();

		internal static int Hit(IEntity source, ICharacter target, int amount, bool spellDamage = true) =>
			Generic.DamageCharFunc.Invoke((IPlayable)source, target, amount, spellDamage);

		/// <summary>A random minion of the native format pool with exactly this cost (null when none).</summary>
		internal static Card RandomMinionOfCost(Game g, int cost, Func<Card, bool> filter = null)
		{
			Card[] pool = GoldwingMinionsCardsGen.FormatPool(g)
				.Where(p => p.Type == CardType.MINION && p.Cost == cost && (filter == null || filter(p))).ToArray();
			if (pool.Length == 0)
				return null;
			g.OnRandomHappened(true);
			return pool[g.Random.Next(pool.Length)];
		}

		internal static Minion Summon(Game g, Controller c, IEntity source, Card card)
		{
			// a draw trigger (Shenanigans, YOP_017) can turn the drawn minion into a spell
			if (card == null || card.Type != CardType.MINION || c.BoardZone.IsFull)
				return null;
			var minion = (Minion)Entity.FromCard(c, card, new EntityData
			{
				{ GameTag.ZONE, (int)Zone.PLAY },
				{ GameTag.DISPLAYED_CREATOR, source.Id }
			});
			Generic.SummonBlock.Invoke(g, minion, -1, source);
			return minion.Zone?.Type == Zone.PLAY ? minion : null;
		}

		internal static void AddToHand(Controller c, IEntity source, Card card)
		{
			if (card == null || c.HandZone.IsFull)
				return;
			GoldwingMinionsCardsGen.AddToHand(c, source, card);
		}

		internal static void ReduceCost(Game g, IEntity source, IPlayable card, int amount)
		{
			if (card != null && amount > 0)
				Generic.AddEnchantmentBlock(g, Cards.FromId("BE_555e"), (IPlayable)source, card, amount);
		}

		/// <summary>
		/// The owner picks one of up to <paramref name="count"/> random enemy hand cards; <paramref name="afterChoose"/>
		/// gets the source and the picked hand entity. recorded games: JAIL_303 offers min(3, hand), JAIL_851 offers 4.
		/// </summary>
		internal static void ChooseEnemyHandCard(Game g, Controller c, IEntity source, int count, ISimpleTask afterChoose)
		{
			IPlayable[] hand = c.Opponent.HandZone.GetAll();
			if (hand.Length == 0)
				return;
			IPlayable[] options = hand.Length <= count ? hand : hand.OrderBy(_ => g.Random.Next()).Take(count).ToArray();
			g.OnRandomHappened(hand.Length > count);
			Generic.QueueChoice(c, new Choice(c)
			{
				ChoiceType = ChoiceType.GENERAL,
				// STACK leaves the picked card in the enemy hand; the after-task gets it as target.
				ChoiceAction = ChoiceAction.STACK,
				Choices = options.Select(p => p.Id).ToList(),
				SourceId = source.Id,
				AfterChooseTask = afterChoose
			});
		}

		/// <summary>All minions on both boards attack a random enemy minion once (CAP_806).</summary>
		internal static void AttackRandomEnemyMinion(Game g, Controller c, Minion attacker)
		{
			List<Minion> enemies = EnemyMinions(c);
			if (enemies.Count == 0 || attacker.IsDead || attacker.ToBeDestroyed)
				return;
			g.OnRandomHappened(enemies.Count > 1);
			Minion defender = enemies[g.Random.Next(enemies.Count)];
			EventMetaData outer = g.CurrentEventData;
			Generic.AttackBlock.Invoke(c, attacker, defender, true, false);
			c.NumOptionsPlayedThisTurn--;
			g.CurrentEventData = outer;
		}

		/// <summary>Summons the minions that were Reborn this game, then each attacks a random enemy minion (CAP_806).</summary>
		internal static void ResurrectReborn(Game g, Controller c, IEntity source)
		{
			List<string> ids = c.RebornThisGame.ToList();
			var minions = new List<Minion>();
			foreach (string id in ids)
			{
				Minion m = Summon(g, c, source, Cards.FromId(id));
				if (m != null)
					minions.Add(m);
			}
			foreach (Minion m in minions)
				AttackRandomEnemyMinion(g, c, m);
		}
	}
}
