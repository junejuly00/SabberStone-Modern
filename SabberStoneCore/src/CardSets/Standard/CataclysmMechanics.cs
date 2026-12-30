// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using M63 = SabberStoneCore.CardSets.Standard.GoldwingMinionsCardsGen;
using M74 = SabberStoneCore.CardSets.Standard.StrangeEnergyMinionsCardsGen;
using M85 = SabberStoneCore.CardSets.Standard.BreakingOutMechanics;

namespace SabberStoneCore.CardSets.Standard
{
	/// <summary>Shared card mechanics.</summary>
	internal static class CataclysmMechanics
	{
		/// <summary>Controller: the turn the spell-damage counter belongs to (CATA_452).</summary>
		internal const GameTag SpellDamageTurn = (GameTag)90860;
		/// <summary>Controller: damage dealt with spells during <see cref="SpellDamageTurn"/>.</summary>
		internal const GameTag SpellDamageDealt = (GameTag)90861;
		/// <summary>Controller: until this turn only spells can be played (BE_EVENT_101).</summary>
		internal const GameTag OnlySpellsUntil = (GameTag)90862;
		/// <summary>Minion: asset id of the card it was transformed from (CATA_567).</summary>
		internal const GameTag OriginalAssetId = (GameTag)90863;
		/// <summary>Spell: entity id of the first minion Tribute Dance chose (DINO_414).</summary>
		internal const GameTag DanceTarget = (GameTag)90864;

		/// <summary>Card in SETASIDE: the turn it was put aside by The Fins Beyond Time (TIME_706).</summary>
		internal const GameTag StashedTurn = (GameTag)90865;
		/// <summary>Controller enchantment of Xenedar (WON_053t3): the next Battlecry this turn triggers twice.</summary>
		internal const string XenedarEnchant = "WON_053te";

		/// <summary>Xenedar: true (once) for the next minion with a Battlecry; the enchantment is spent.</summary>
		internal static bool ConsumeXenedar(Minion m)
		{
			if (!m.HasBattleCry)
				return false;
			Enchantment e = m.Controller.AppliedEnchantments?.FirstOrDefault(x => x.Card.Id == XenedarEnchant);
			if (e == null)
				return false;
			e.Remove();
			return true;
		}

		/// <summary>
		/// Husk, Eternal Reaper (TIME_618): a hero that would die with the "Eternal Life" enchantment spends up to 20 Corpses
		/// and comes back with that much Health. Called by the game before a dead hero ends it.
		/// </summary>
		internal static void ReviveHeroes(Game g)
		{
			foreach (Controller c in new[] { g.Player1, g.Player2 })
			{
				Hero hero = c.Hero;
				if (hero == null || !hero.ToBeDestroyed)
					continue;
				Enchantment e = hero.AppliedEnchantments?.FirstOrDefault(x => x.Card.Id == "TIME_618e");
				if (e == null)
					continue;
				e.Remove();
				int spent = c.SpendUpToCorpses(20);
				if (spent <= 0)
					continue;
				hero.ToBeDestroyed = false;
				hero.Damage = hero.BaseHealth - spent;
				Generic.AddEnchantmentBlock(g, Cards.FromId("TIME_618e2"), hero, hero);
			}
		}

		/// <summary>Casts a spell at a random enemy target; a spell that needs a target and has none is not cast.</summary>
		internal static void CastAtEnemies(Game g, Controller c, IEntity source, Card card)
		{
			var spell = (Spell)Entity.FromCard(c, card, new EntityData { { GameTag.CREATOR, source.Id } });
			if (card.MustHaveTargetToPlay && !spell.ValidPlayTargets.Any(t => t.Controller != c))
				return;
			new Tasks.SimpleTasks.CastRandomSpellTask(preferEnemyTargets: true).Process(g, c, source, spell);
		}

		/// <summary>Colossal appendages of the Colossals (the snapshot lists them only by id suffix).</summary>
		internal static readonly Dictionary<string, string[]> Limbs = new Dictionary<string, string[]>
		{
			{ "CATA_153", new[] { "CATA_153t", "CATA_153t1" } },
			{ "CATA_300", new[] { "CATA_300t1", "CATA_300t2", "CATA_300t3" } },
			{ "CATA_488", new[] { "CATA_488t", "CATA_488t2" } }
		};

		/// <summary>The minion attacks a random enemy character (hero included).</summary>
		internal static void AttackRandomEnemy(Game g, Controller c, Minion attacker)
		{
			List<ICharacter> enemies = M85.Enemies(c);
			if (enemies.Count == 0 || attacker.IsDead || attacker.ToBeDestroyed)
				return;
			g.OnRandomHappened(enemies.Count > 1);
			ICharacter defender = enemies[g.Random.Next(enemies.Count)];
			EventMetaData outer = g.CurrentEventData;
			Generic.AttackBlock.Invoke(c, attacker, defender, true, false);
			c.NumOptionsPlayedThisTurn--;
			g.CurrentEventData = outer;
		}

		/// <summary>
		/// How many times the controller's spell damage doubles: Prophet Velen and the like (SPELLPOWER_DOUBLE) plus a
		/// wielded Atiesh the Greatstaff (TIME_890t). Atiesh's healing is doubled in Character.TakeHeal.
		/// </summary>
		internal static int SpellDoubling(Controller c) =>
			c.ControllerAuraEffects[GameTag.SPELLPOWER_DOUBLE] + (c.Hero?.Weapon?.Card.Id == "TIME_890t" ? 1 : 0);

		internal static int SpellDamageThisTurn(Controller c) =>
			c[SpellDamageTurn] == c.Game.Turn ? c[SpellDamageDealt] : 0;

		internal static void OnDamageDealt(IPlayable source, int damage)
		{
			if (damage <= 0 || !(source is Spell))
				return;
			Controller c = source.Controller;
			if (c[SpellDamageTurn] != c.Game.Turn)
			{
				c[SpellDamageTurn] = c.Game.Turn;
				c[SpellDamageDealt] = 0;
			}
			c[SpellDamageDealt] += damage;
		}

		internal static bool CanPlay(IPlayable p) =>
			p.Controller[OnlySpellsUntil] == 0 || p.Controller[OnlySpellsUntil] != p.Game.Turn || p.Card.Type == CardType.SPELL;

		internal static void AddCoin(Controller c, IEntity source) =>
			M85.AddToHand(c, source, Cards.FromId("GAME_005"));

		/// <summary>Deals damage with a spell (spell damage applies) or any other source.</summary>
		internal static int Hit(IEntity source, ICharacter target, int amount) =>
			M85.Hit(source, target, amount, source is Spell);

		/// <summary>Alive minions on both boards, mine first.</summary>
		internal static List<Minion> AllMinions(Controller c) =>
			M74.Row(c).Concat(M74.Row(c.Opponent)).Where(m => !m.Untouchable && !m.ToBeDestroyed && m.Health > 0).ToList();

		internal static List<T> Shuffled<T>(Game g, IEnumerable<T> items)
		{
			List<T> list = items.ToList();
			g.OnRandomHappened(list.Count > 1);
			return list.OrderBy(_ => g.Random.Next()).ToList();
		}

		/// <summary>A random format-pool minion of this exact cost (null when none).</summary>
		internal static Card RandomMinion(Game g, Func<Card, bool> filter) =>
			M63.RandomCard(g, p => p.Type == CardType.MINION && filter(p));

		/// <summary>Fyrakk the Blazing is immune to Fire spells (FIR_959).</summary>
		internal static bool ImmuneTo(IPlayable source, ICharacter target) =>
			target is Minion m && m.Card.Id == "FIR_959" && !m.IsSilenced && source is Spell sp &&
			sp.Card[GameTag.SPELL_SCHOOL] == FireSchool;

		internal const int FireSchool = 2;

		/// <summary>
		/// Commander Geddon (CATA_591): instead of drawing at the start of the turn, Discover a card from the deck
		/// (it costs 3 less) and destroy the other offered cards. Returns true when the draw was replaced.
		/// </summary>
		internal static bool ReplaceTurnDraw(Game g, Controller c)
		{
			// Chronochiller (TIME_617): while it is on the board, its owner no longer draws at the start of their turn.
			if (c.BoardZone.Any(m => m.Card.Id == "TIME_617" && !m.IsSilenced && !m.IsDead && !m.ToBeDestroyed))
				return true;
			if (c.AppliedEnchantments == null || !c.AppliedEnchantments.Any(e => e.Card.Id == "CATA_591e"))
				return false;
			List<List<IPlayable>> groups = c.DeckZone.GroupBy(p => p.Card.Id).Select(grp => grp.ToList()).ToList();
			if (groups.Count == 0)
				return true;
			var picked = new List<IPlayable>();
			while (picked.Count < 3 && groups.Count > 0)
			{
				int i = g.Random.Next(groups.Count);
				List<IPlayable> grp = groups[i];
				groups.RemoveAt(i);
				picked.Add(grp[g.Random.Next(grp.Count)]);
			}
			g.OnRandomHappened(true);
			int[] pickedIds = picked.Select(p => p.Id).ToArray();
			Generic.CreateChoiceCards.Invoke(c, c.Hero, null, ChoiceType.GENERAL, ChoiceAction.STACK,
				picked.Select(p => p.Card).ToArray(), new Tasks.SimpleTasks.CustomTask((g2, c2, s2, t2, st2) =>
				{
					if (!(t2 is IPlayable copy) || !g2.IdEntityDic.TryGetValue(copy[GameTag.LINKED_ENTITY], out IPlayable original))
						return;
					foreach (IPlayable other in c2.DeckZone.Where(p => p != original && pickedIds.Contains(p.Id)).ToList())
						CeaselessCardsGen.RecordDestroyedCard(g2, c2.DeckZone.Remove(other));
					IPlayable drawn = Generic.Draw(c2, original);
					if (drawn != null)
						M85.ReduceCost(g2, c2.Hero, drawn, 3);
				}));
			Choice choice = EmeraldDreamMechanics.LastChoice(c);
			for (int i = 0; i < choice.Choices.Count; i++)
				g.IdEntityDic[choice.Choices[i]][GameTag.LINKED_ENTITY] = picked[i].Id;
			return true;
		}
	}
}
