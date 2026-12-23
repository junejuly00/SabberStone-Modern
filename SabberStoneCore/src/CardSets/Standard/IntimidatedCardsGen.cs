// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using M71 = SabberStoneCore.CardSets.Standard.CoreMechanics;
using M74 = SabberStoneCore.CardSets.Standard.StrangeEnergyMinionsCardsGen;
using M85 = SabberStoneCore.CardSets.Standard.BreakingOutMechanics;

namespace SabberStoneCore.CardSets.Standard
{
	/// <summary>
	/// family E: cost, last turn, counters. Rules from the snapshot text and replays
	///
	/// </summary>
	internal static class IntimidatedCardsGen
	{
		/// <summary>SPELL_SCHOOL values (SpellSchoolMetadata): Holy, Shadow, Fel.</summary>
		private const int Holy = 5, Shadow = 6, Fel = 7;

		private static bool CastSchool(Controller c, int school) =>
			c.CardsPlayedThisTurn.Any(card => card.Type == CardType.SPELL && card[GameTag.SPELL_SCHOOL] == school);

		/// <summary>The owner's previous turn is two game turns back.</summary>
		private static bool CastSpellLastTurn(Controller c) =>
			c.PlayHistory.Any(e => e.Turn == c.Game.Turn - 2 && e.SourceCard.Type == CardType.SPELL);

		private static readonly Dictionary<PlayReq, int> MinionTarget = new Dictionary<PlayReq, int>
		{
			{ PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
		};

		private static void SetHealthToOne(Game g, IEntity source, Minion minion)
		{
			minion.Damage = 0;
			M74.Enchant(g, source, minion, "CATA_554e");
		}

		internal static void AddAll(IDictionary<string, CardDef> cards)
		{
			// [CATA_554] Earthen Roar - Set an enemy minion's Health to 1. If you're holding a Dragon, pick another.
			// Replays: DAMAGE goes to 0, then the enchantment sets HEALTH 1; with a Dragon in hand (POWERED_UP) a second
			// enemy minion gets its own enchantment. The second pick is the player's, among the other enemy minions.
			cards["CATA_554"] = new CardDef(
				new Dictionary<PlayReq, int>
				{
					{ PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
				},
				new Power
				{
					PowerTask = new CustomTask((g, c, s, t, st) =>
					{
						if (!(t is Minion first))
							return;
						bool dragon = c.HandZone.Any(h => h.Card.Type == CardType.MINION && h.Card.IsRace(Race.DRAGON));
						SetHealthToOne(g, s, first);
						if (!dragon)
							return;
						List<IPlayable> others = M85.EnemyMinions(c)
							.Where(m => m != first && !m.HasStealth && !m.IsImmune && !m.CantBeTargetedBySpells)
							.Cast<IPlayable>().ToList();
						M71.ChooseEntities(c, s, others, new CustomTask((g2, c2, s2, t2, st2) =>
						{
							if (t2 is Minion second && M85.Alive(second))
								SetHealthToOne(g2, s2, second);
						}));
					})
				});
			cards["CATA_554e"] = new CardDef(new Power { Enchant = new Enchant(Effects.SetMaxHealth(1)) });

			// [CATA_135] Mossbinding - Summon two 1/2 Golems. Spend all your Mana to give them +1/+1 for each Mana spent.
			// Replays: the Mana spent is what is left after paying for the card (temporary Mana included); the second
			// Golem is enchanted first, both with TAG_SCRIPT_DATA_NUM_1 = Mana spent.
			cards["CATA_135"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					int spent = c.RemainingMana;
					var golems = new List<Minion>();
					for (int i = 0; i < 2; i++)
					{
						Minion golem = M85.Summon(g, c, s, Cards.FromId("CATA_135t"));
						if (golem != null)
							golems.Add(golem);
					}
					c.UseAllMana();
					Generic.NotifyManaSpent(c, (IPlayable)s, spent);
					if (spent > 0)
						for (int i = golems.Count - 1; i >= 0; i--)
							M74.Enchant(g, s, golems[i], "CATA_135e", spent);
				})
			});
			cards["CATA_135t"] = new CardDef();
			cards["CATA_135e"] = new CardDef(new Power
			{
				Enchant = SabberStoneCore.Enchants.Enchants.AddAttackHealthScriptTag
			});

			// [TIME_714] Chrono-Lord Epoch - Battlecry: Destroy all minions that your opponent played last turn.
			// Replays: exactly the minions the opponent played from hand on their previous turn and that are still in
			// play (summoned tokens are not touched); all are marked and die together.
			cards["TIME_714"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					Controller op = c.Opponent;
					List<Minion> victims = op.PlayHistory
						.Where(e => e.Turn == g.Turn - 1 && e.SourceCard.Type == CardType.MINION)
						.Select(e => g.IdEntityDic.TryGetValue(e.SourceId, out IPlayable p) ? p as Minion : null)
						.Where(m => m != null && m.Zone == op.BoardZone && m.Controller == op).Distinct().ToList();
					foreach (Minion victim in victims)
						victim.Destroy();
					g.DeathProcessingAndAuraUpdate();
				})
			});

			// [TLC_462] Unearthed Artifacts - Summon a random 2-Cost minion. If you've Discovered this turn, summon a
			// random 4-Cost minion instead. (GameTag)90023 is the turn of the last Discover pick (Choose.cs ChoicePick).
			cards["TLC_462"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
					M85.Summon(g, c, s, M85.RandomMinionOfCost(g, c[(GameTag)90023] == g.Turn ? 4 : 2)))
			});

			// [BT_110] Torrent - Deal $8 damage to a minion. Costs (3) less if you cast a spell last turn.
			// Replays: cost 1 after a spell played on the owner's previous turn, 4 after minions/weapons/locations.
			cards["BT_110"] = new CardDef(MinionTarget, new Power
			{
				PowerTask = new DamageTask(8, EntityType.TARGET, true),
				Aura = new AdaptiveCostEffect(p => CastSpellLastTurn(p.Controller) ? 3 : 0)
			});

			// [REV_378] Forensic Duster - Battlecry: Your opponent's minions cost (1) more next turn.
			// The enchantment sits on the opponent (JAM_006 pattern) and goes away when their turn ends.
			cards["REV_378"] = new CardDef(new Power
			{
				PowerTask = new AddEnchantmentTask("REV_378e", EntityType.OP_CONTROLLER)
			});
			cards["REV_378e"] = new CardDef(new Power
			{
				Aura = new Aura(AuraType.OP_HAND, Effects.AddCost(1))
				{
					Condition = SelfCondition.IsMinion,
					RemoveTrigger = (TriggerType.TURN_END, SelfCondition.IsOpTurn)
				}
			});

			// [CATA_305] Incensed Matriarch - At the end of your turn, if this is at full Health, gain +3 Health.
			// The same trigger as the Assemble half of this card (AssembleHalfEffects): the condition is on the trigger, so a
			// composed minion that takes this half as its top keeps it .
			cards["CATA_305"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_END)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					TriggerActivation = TriggerActivation.PLAY,
					OwnerCondition = (owner, sender) => owner is ICharacter character && character.Damage == 0,
					SingleTask = new AddEnchantmentTask("CATA_305e", EntityType.SOURCE)
				}
			});
			cards["CATA_305e"] = new CardDef(new Power { Enchant = new Enchant(Effects.Health_N(3)) });

			// [SW_451] Metamorfin - Taunt. Battlecry: If you've cast a Fel spell this turn, gain +2/+2.
			cards["SW_451"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (CastSchool(c, Fel))
						M74.Enchant(g, s, s, "SW_451e");
				})
			});
			cards["SW_451e"] = new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(2)) });

			// [TLC_819] Gladesong Siren - Lifesteal. Costs (1) if you've cast a Holy and Shadow spell this turn.
			cards["TLC_819"] = new CardDef(new Power
			{
				Aura = new AdaptiveCostEffect(p => 1, EffectOperator.SET,
					new SelfCondition(me => CastSchool(me.Controller, Holy) && CastSchool(me.Controller, Shadow)))
			});

			// [WW_354] Fistful of Corpses - Deal damage to a minion equal to your Corpses.
			// Replays (6 casts): damage = Corpses at the cast, the Corpses stay.
			cards["WW_354"] = new CardDef(MinionTarget, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (t is Minion m && c.Corpses > 0)
						M85.Hit(s, m, c.Corpses);
				})
			});

			// [CORE_BT_035] Chaos Strike - Give your hero +2 Attack this turn. Draw a card.
			// Replays: BT_035e on the hero, then the draw.
			cards["CORE_BT_035"] = new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(
					new AddEnchantmentTask("BT_035e", EntityType.HERO),
					new DrawTask())
			});
			// [BT_035] Chaos Strike (Wild) - the same card as CORE_BT_035.
			cards["BT_035"] = cards["CORE_BT_035"];
			cards["BT_035e"] = new CardDef(new Power { Enchant = new Enchant(Effects.Attack_N(2)) { IsOneTurnEffect = true } });

			// [TLC_823] Cower in Fear - Deal $3 damage to a minion. The next Beast you play this turn costs (2) less.
			// Replays: TLC_823e1 on the player, one-turn effect.
			cards["TLC_823"] = new CardDef(MinionTarget, new Power
			{
				PowerTask = ComplexTask.Create(
					new DamageTask(3, EntityType.TARGET, true),
					new AddEnchantmentTask("TLC_823e1", EntityType.CONTROLLER))
			});
			cards["TLC_823e1"] = new CardDef(new Power
			{
				Aura = new Aura(AuraType.HAND, Effects.ReduceCost(2))
				{
					Condition = SelfCondition.IsRace(Race.BEAST),
					RemoveTrigger = (TriggerType.PLAY_MINION, SelfCondition.IsRace(Race.BEAST))
				}
			});

			// [WON_090] Pebbly Page - Battlecry: Draw an Overload card. You can't be Overloaded this turn.
			// Replays: OVERLOAD_LOCKED goes to 0, WON_090e (one-turn) lands on the player, then the draw. While the
			// enchantment lives, Overload added by the cards the player plays is taken back at once.
			cards["WON_090"] = new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(
					new CustomTask((g, c, s, t, st) => c.OverloadLocked = 0),
					new AddEnchantmentTask("WON_090e", EntityType.CONTROLLER),
					ComplexTask.DrawFromDeck(1, new SelfCondition(p => p.Card.HasOverload)))
			});
			cards["WON_090e"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.OVERLOAD)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					FastExecution = true,
					SingleTask = new CustomTask((g, c, s, t, st) =>
						c.OverloadOwed = Math.Max(0, c.OverloadOwed - g.CurrentEventData.EventNumber))
				}
			});
		}
	}
}
