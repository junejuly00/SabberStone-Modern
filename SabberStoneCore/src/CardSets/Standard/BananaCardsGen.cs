// SPDX-License-Identifier: AGPL-3.0-or-later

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
using M64 = SabberStoneCore.CardSets.Standard.EmeraldDreamMechanics;
using M74 = SabberStoneCore.CardSets.Standard.StrangeEnergyMinionsCardsGen;
using M85 = SabberStoneCore.CardSets.Standard.BreakingOutMechanics;

namespace SabberStoneCore.CardSets.Standard
{
	/// <summary>
	/// Hard queue, family C: cost modifiers and counters. Rules from the card text and replays.
	/// </summary>
	internal static class BananaCardsGen
	{
		/// <summary>Controller tag: damage its hero took during the opponent's last turn (set in Game at the turn end).</summary>
		internal const GameTag DamageOnOpponentTurn = (GameTag)103003;
		/// <summary>Controller tag: number of Discover picks this game (QuestCardsGen.OnDiscover).</summary>
		internal const GameTag DiscoveredThisGame = (GameTag)103004;

		private const int Nature = 4;   // SPELL_SCHOOL value (SpellSchoolMetadata)

		private static bool FromAnotherClass(Card card, Controller c) =>
			card.Class != CardClass.NEUTRAL && !Cards.IsClassCard(card, c.HeroClass);

		private static readonly Dictionary<PlayReq, int> MinionTarget = new Dictionary<PlayReq, int>
		{
			{ PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
		};

		/// <summary>Bunch of Bananas: +1/+1, then the next banana goes to the hand.</summary>
		private static CardDef Banana(string next) => new CardDef(MinionTarget, new Power
		{
			PowerTask = next == null
				? (ISimpleTask)new AddEnchantmentTask("ETC_201e", EntityType.TARGET)
				: ComplexTask.Create(
					new AddEnchantmentTask("ETC_201e", EntityType.TARGET),
					new CustomTask((g, c, s, t, st) => M64.AddCopy(c, s, Cards.FromId(next))))
		});

		/// <summary>Forbidden Fruit: spend all the Mana left; returns the amount.</summary>
		private static int SpendAllMana(Controller c, IEntity s)
		{
			int spent = c.UseAllMana();
			Generic.NotifyManaSpent(c, (IPlayable)s, spent);
			return spent;
		}

		internal static void AddAll(IDictionary<string, CardDef> cards)
		{
			// [VAC_700] Snatch and Grab - Destroy two random enemy minions. Costs (1) less for each card you've played
			// from another class (this game; neutral cards are no class).
			cards["VAC_700"] = new CardDef(new Power
			{
				Aura = new AdaptiveCostEffect(p => p.Controller.PlayHistory.Count(e => e.SourceCard != null &&
					e.SourceController == p.Controller.PlayerId && FromAnotherClass(e.SourceCard, p.Controller))),
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					List<Minion> pool = M85.EnemyMinions(c).Where(m => !(m is Location) && !m.ToBeDestroyed && !m.Untouchable).ToList();
					for (int i = 0; i < 2 && pool.Count > 0; i++)
					{
						Minion victim = M74.RandomOf(g, pool);
						pool.Remove(victim);
						victim.Destroy();
					}
					g.DeathProcessingAndAuraUpdate();
				})
			});

			// [AV_135] Stormpike Marshal - Taunt. If you took 5 or more damage on your opponent's turn, this costs (1).
			cards["AV_135"] = new CardDef(new Power
			{
				Aura = new AdaptiveCostEffect(p => 1, EffectOperator.SET,
					new SelfCondition(p => p.Controller[DamageOnOpponentTurn] >= 5))
			});

			// [BAR_552] Scabbs Cutterbutter - Combo: The next two cards you play this turn cost (2) less.
			// BAR_552o on the player: a hand Aura, removed after two plays or at the end of the turn.
			cards["BAR_552"] = new CardDef(new Power
			{
				ComboTask = new AddEnchantmentTask("BAR_552o", EntityType.CONTROLLER)
			});
			cards["BAR_552o"] = new CardDef(new Power
			{
				Aura = new Aura(AuraType.HAND, Effects.ReduceCost(2)),
				Trigger = new MultiTrigger(
					new Trigger(TriggerType.PLAY_CARD)
					{
						TriggerSource = TriggerSource.FRIENDLY,
						SingleTask = new CustomTask((g, c, s, t, st) =>
						{
							if (!(s is Enchantment e))
								return;
							e[GameTag.TAG_SCRIPT_DATA_NUM_1]++;
							if (e[GameTag.TAG_SCRIPT_DATA_NUM_1] >= 2)
								e.Remove();
						})
					},
					new Trigger(TriggerType.TURN_END)
					{
						TriggerSource = TriggerSource.FRIENDLY,
						SingleTask = new CustomTask((g, c, s, t, st) => (s as Enchantment)?.Remove())
					})
			});

			// [ETC_742] Rolling Stone - Rush. Battlecry: If the last card you played costs (1), gain +1/+1.
			// "Costs (1)": the Mana paid for that card.
			cards["ETC_742"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					PlayHistoryEntry[] before = c.PlayHistory.Where(e => e.SourceId != s.Id && e.SourceId > 0).ToArray();
					if (before.Length == 0 || !g.IdEntityDic.TryGetValue(before[before.Length - 1].SourceId, out IPlayable last))
						return;
					if (((Playable)last).PlayedManaCost == 1)
						M74.Enchant(g, s, s, "ETC_742e");
				})
			});
			cards["ETC_742e"] = new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(1)) });

			// [TTN_831] Crash of Thunder - Deal $3 damage to all enemies. Costs (1) less for each Nature spell you've cast
			// this turn.
			cards["TTN_831"] = new CardDef(new Power
			{
				Aura = new AdaptiveCostEffect(p => p.Controller.CardsPlayedThisTurn.Count(card =>
					card.Type == CardType.SPELL && card[GameTag.SPELL_SCHOOL] == Nature)),
				PowerTask = new DamageTask(3, EntityType.ENEMIES, true)
			});

			// [AV_114] Shivering Sorceress - Battlecry: Reduce the Cost of the highest Cost spell in your hand by (1).
			// Ties: a random one of them.
			cards["AV_114"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					List<IPlayable> spells = c.HandZone.Where(p => p.Card.Type == CardType.SPELL).ToList();
					if (spells.Count == 0)
						return;
					int top = spells.Max(p => p.Cost);
					M74.Enchant(g, s, M74.RandomOf(g, spells.Where(p => p.Cost == top).ToList()), "AV_114e");
				})
			});
			cards["AV_114e"] = new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(1)) });

			// [GDB_237] Alien Encounters - Summon two 2/5 Beasts with Taunt. Costs (1) less for each card you Discovered
			// this game.
			cards["GDB_237"] = new CardDef(new Power
			{
				Aura = new AdaptiveCostEffect(p => p.Controller[DiscoveredThisGame]),
				PowerTask = new SummonTask("GDB_237t", 2)
			});
			cards["GDB_237t"] = new CardDef();

			// [VAC_332] Sea Shill - Battlecry: The next card you play from another class costs (2) less.
			cards["VAC_332"] = new CardDef(new Power
			{
				PowerTask = new AddEnchantmentTask("VAC_332e", EntityType.CONTROLLER)
			});
			var anotherClass = new SelfCondition(p => FromAnotherClass(p.Card, p.Controller));
			cards["VAC_332e"] = new CardDef(new Power
			{
				Aura = new Aura(AuraType.HAND, Effects.ReduceCost(2))
				{
					Condition = anotherClass,
					RemoveTrigger = (TriggerType.PLAY_CARD, anotherClass)
				}
			});

			// [ETC_201] Bunch of Bananas - Give a minion +1/+1. (3 Bananas left!) Each cast gives the next banana.
			cards["ETC_201"] = Banana("ETC_201t");
			cards["ETC_201t"] = Banana("ETC_201t2");
			cards["ETC_201t2"] = Banana(null);
			cards["ETC_201e"] = new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(1)) });

			// [YOG_529] Forbidden Fruit - Spend all your Mana. Choose One - Gain that much Attack this turn; or twice as
			// much Armor.
			cards["YOG_529"] = new CardDef(new Power());
			cards["YOG_529a"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					int spent = SpendAllMana(c, s);
					if (spent > 0)
						M74.Enchant(g, s, c.Hero, "YOG_529e", spent);
				})
			});
			cards["YOG_529b"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					int spent = SpendAllMana(c, s);
					if (spent > 0)
						new ArmorTask(2 * spent).Process(g, c, s, t, st);
				})
			});
			cards["YOG_529e"] = new CardDef(new Power
			{
				Enchant = new Enchant(Effects.Attack_N(0)) { UseScriptTag = true, IsOneTurnEffect = true }
			});

			// [WW_383] Dryscale Deputy - Battlecry: The next time you draw a spell, get a copy of it.
			cards["WW_383"] = new CardDef(new Power
			{
				PowerTask = new AddEnchantmentTask("WW_383e", EntityType.CONTROLLER)
			});
			cards["WW_383e"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.DRAW)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					Condition = new SelfCondition(p => p.Card.Type == CardType.SPELL),
					RemoveAfterTriggered = true,
					SingleTask = new CustomTask((g, c, s, t, st) =>
					{
						if (t is IPlayable drawn)
							M64.AddCopy(c, s, drawn.Card);
					})
				}
			});
		}
	}
}
