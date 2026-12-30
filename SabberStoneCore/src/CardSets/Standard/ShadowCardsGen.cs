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
using SabberStoneCore.Model.Zones;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using M63 = SabberStoneCore.CardSets.Standard.GoldwingMinionsCardsGen;
using M69 = SabberStoneCore.CardSets.Standard.CardEventCounters;
using M72 = SabberStoneCore.CardSets.Standard.OldGodCardsGen;
using M74 = SabberStoneCore.CardSets.Standard.StrangeEnergyMinionsCardsGen;

namespace SabberStoneCore.CardSets.Standard
{
	/// <summary>
	/// Elder Word (an Essence on the player repeats the spell after the next Shadow spell),
	/// the C'Thun abilities of the BE set, Blade of The Black Empire and Zer'Ontu. The rules come from the snapshot text
	/// and the recorded games.
	/// </summary>
	internal static class ShadowCardsGen
	{
		private const int ShadowSchool = 6;

		/// <summary>Weapon tag of BE_227: a Shadow spell was cast this turn.</summary>
		internal const GameTag ShadowCastThisTurn = (GameTag)90700;

		private const string Cthun = "BE_013";
		private const string Glare = "BE_013t3";

		private static bool IsShadowSpell(IEntity p) => p is Spell s && s.Card[GameTag.SPELL_SCHOOL] == ShadowSchool;

		private static bool Alive(ICharacter ch) => ch != null && !ch.ToBeDestroyed && ch.Health > 0;

		// ------------------------------------------------------------------
		// Elder Word
		// ------------------------------------------------------------------

		/// <summary>The effect of an Elder Word, for the played spell and for the copy the Essence casts.</summary>
		private static readonly Dictionary<string, Action<Game, Controller, IPlayable>> ElderEffects =
			new Dictionary<string, Action<Game, Controller, IPlayable>>
			{
				// [BE_221] Elder Word: Foresight - Draw a card and reduce its Cost by (2).
				["BE_221"] = (g, c, source) =>
				{
					IPlayable drawn = Generic.Draw(c);
					if (drawn != null && drawn.Zone is HandZone)
						M74.Enchant(g, source, drawn, "BE_221e2");
				},
				// [BE_222] Elder Word: Manifest - Summon a 5/5 Voidwing with Lifesteal.
				["BE_222"] = (g, c, source) => M63.Summon(g, c, source, Cards.FromId("BE_222t")),
				// [BE_223] Elder Word: Flay - Deal $3 damage to a random enemy.
				["BE_223"] = (g, c, source) =>
				{
					List<ICharacter> enemies = M74.Row(c.Opponent).Where(m => !m.Untouchable && Alive(m)).Cast<ICharacter>()
						.Append(c.Opponent.Hero).Where(Alive).ToList();
					if (enemies.Count == 0)
						return;
					g.OnRandomHappened(enemies.Count > 1);
					Generic.DamageCharFunc.Invoke(source, enemies[g.Random.Next(enemies.Count)], 3, true);
				}
			};

		/// <summary>
		/// The Essence of a Shadow spell played after the Elder Word was cast: the copy of the Elder Word is cast (its effect
		/// only: no new Essence, so no chain) and the Essence is spent. Triggers are validated when a spell starts, so the
		/// spell that created the Essence does not trigger it (replay f2f2df71, turn 8).
		/// </summary>
		private static CardDef Essence(string elderWord) => new CardDef(new Power
		{
			Trigger = new Trigger(TriggerType.AFTER_CAST)
			{
				TriggerSource = TriggerSource.FRIENDLY,
				Condition = new SelfCondition(IsShadowSpell),
				SingleTask = new CustomTask((g, c, s, t, st) =>
				{
					var essence = (Enchantment)s;
					essence.Remove();
					var copy = (Spell)Entity.FromCard(c, Cards.FromId(elderWord), new EntityData { { GameTag.CREATOR, essence.Id } },
						c.SetasideZone);
					ElderEffects[elderWord](g, c, copy);
				})
			}
		});

		private static CardDef ElderWord(string id) => new CardDef(new Power
		{
			PowerTask = new CustomTask((g, c, s, t, st) =>
			{
				ElderEffects[id](g, c, (IPlayable)s);
				Generic.AddEnchantmentBlock(g, Cards.FromId(id + "e"), (IPlayable)s, c);
			})
		});

		// ------------------------------------------------------------------
		// C'Thun abilities
		// ------------------------------------------------------------------

		/// <summary>
		/// Choose one of the four C'Thun abilities (without <paramref name="exclude"/>) and trigger it; Glare asks for an
		/// enemy minion (the pattern of BE_204). <paramref name="after"/> runs with the picked ability once it is resolved.
		/// </summary>
		private static void ChooseCthunAbility(Controller c, IEntity source, string exclude, Action<Game, Controller, IPlayable> after)
		{
			Card[] abilities = M72.AbilityIds(Cthun).Where(id => id != exclude).Select(Cards.FromId).ToArray();
			Generic.CreateChoiceCards.Invoke(c, source, null, ChoiceType.GENERAL, ChoiceAction.STACK, abilities,
				new CustomTask((g, c2, s2, t2, st2) =>
				{
					if (!(t2 is IPlayable ability))
						return;
					if (ability.Card.Id != Glare)
					{
						M72.UseCthunAbility(g, c2, ability);
						after?.Invoke(g, c2, ability);
						return;
					}
					var targets = c2.Opponent.BoardZone.GetAll().Where(m => !m.IsDead && !m.ToBeDestroyed && !m.Untouchable &&
						!m.HasStealth && !m.IsImmune && !m.CantBeTargetedBySpells).Cast<IPlayable>().ToList();
					if (targets.Count == 0)
					{
						after?.Invoke(g, c2, ability);
						return;
					}
					CoreMechanics.ChooseEntities(c2, ability, targets,
						new CustomTask((g3, c3, s3, t3, st3) =>
						{
							var chosen = (IPlayable)s3;
							if (t3 is ICharacter target)
								M72.UseCthunAbility(g3, c3, chosen, target);
							after?.Invoke(g3, c3, chosen);
						}));
				}));
		}

		// ------------------------------------------------------------------

		internal static void AddAll(IDictionary<string, CardDef> cards)
		{
			// Elder Word: the spell and its Essence (an enchantment on the player that lives until it triggers)
			foreach (string id in ElderEffects.Keys)
			{
				cards[id] = ElderWord(id);
				cards[id + "e"] = Essence(id);
			}
			cards["BE_221e1"] = new CardDef();   // the marker the server puts on the drawn copies, no effect of its own
			cards["BE_221e2"] = new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(2)) });
			cards["BE_222t"] = new CardDef();

			// [BE_012] Dark Deacon - Battlecry: If you've cast 2 Shadow spells while holding this, choose a C'Thun ability to trigger.
			M69.HoldingCards.Add("BE_012");
			cards["BE_012"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (M69.SpellsWhileHeld((IPlayable)s).Count(sp => sp[GameTag.SPELL_SCHOOL] == ShadowSchool) >= 2)
						ChooseCthunAbility(c, s, null, null);
				})
			});

			// [BE_014] Spawn of C'Thun - Battlecry: If C'Thun started in your deck, choose one of its abilities to trigger.
			cards["BE_014"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (M69.StartingDeckCardIds(c).Contains(Cthun))
						ChooseCthunAbility(c, s, null, null);
				})
			});

			// [BE_771] Tentacle Lash - After your hero attacks, reduce the Cost of C'Thun by (1). Choose a C'Thun ability to trigger.
			// Replays: only the C'Thun cards in the hand get cheaper.
			cards["BE_771"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_ATTACK)
				{
					TriggerSource = TriggerSource.HERO,
					SingleTask = new CustomTask((g, c, s, t, st) =>
					{
						foreach (IPlayable cthun in c.HandZone.Where(p => p.Card.Id == Cthun).ToList())
							Effects.ReduceCost(1).ApplyTo(cthun);
						ChooseCthunAbility(c, s, null, null);
					})
				}
			});

			// [BE_778] Watch Over - Choose two different C'Thun abilities to trigger.
			// Replay 87774ac7: four options, then three without the ability already used.
			cards["BE_778"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
					ChooseCthunAbility(c, s, null, (g2, c2, first) => ChooseCthunAbility(c2, s, first.Card.Id, null)))
			});

			// [BE_227] Blade of The Black Empire - At the end of your turn, if you have cast a Shadow spell, the enemy takes
			// fatigue. Otherwise you do. Replay e095eb4c: the weapon remembers the cast (script data) and resets at the end.
			cards["BE_227"] = new CardDef(new Power
			{
				Trigger = new MultiTrigger(
					new Trigger(TriggerType.AFTER_CAST)
					{
						TriggerSource = TriggerSource.FRIENDLY,
						Condition = new SelfCondition(IsShadowSpell),
						SingleTask = new CustomTask((g, c, s, t, st) => s[ShadowCastThisTurn] = 1)
					},
					new Trigger(TriggerType.TURN_END)
					{
						SingleTask = new CustomTask((g, c, s, t, st) =>
						{
							Controller victim = s[ShadowCastThisTurn] > 0 ? c.Opponent : c;
							s[ShadowCastThisTurn] = 0;
							int fatigue = victim.Hero.Fatigue == 0 ? 1 : victim.Hero.Fatigue + 1;
							Generic.DamageCharFunc.Invoke(victim.Hero, victim.Hero, fatigue, false);
						})
					})
			});

			// [BE_790] Zer'Ontu - Taunt. Battlecry: Summon a 0, 1, and 2-Attack minion from your deck. Gain their stats.
			// Replay 4bdd680a: one enchantment with the sum of the summoned stats.
			cards["BE_790"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					int attack = 0, health = 0;
					bool summoned = false;
					foreach (int wanted in new[] { 0, 1, 2 })
					{
						if (c.BoardZone.IsFull)
							break;
						Minion pick = M74.RandomOf(g, c.DeckZone.OfType<Minion>()
							.Where(m => m.Card.Type == CardType.MINION && m.AttackDamage == wanted).ToList());
						if (pick == null)
							continue;
						c.DeckZone.Remove(pick);
						Generic.SummonBlock.Invoke(g, pick, -1, s);
						if (pick.Zone?.Type != Zone.PLAY)
							continue;
						summoned = true;
						attack += pick.AttackDamage;
						health += pick.Health;
					}
					if (summoned)
						Generic.AddEnchantmentBlock(g, Cards.FromId("BE_790e"), (IPlayable)s, s, attack, health);
				})
			});
			cards["BE_790e"] = new CardDef(new Power { Enchant = new Enchant(Effects.Attack_N(0), Effects.Health_N(0)) { UseScriptTag = true } });
		}
	}
}
