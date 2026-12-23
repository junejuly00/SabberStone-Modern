// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using M = SabberStoneCore.CardSets.Standard.EmeraldDreamMechanics;
using M74 = SabberStoneCore.CardSets.Standard.StrangeEnergyMinionsCardsGen;

namespace SabberStoneCore.CardSets.Standard
{
	/// <summary>
	/// quests: Battle at the End Time, Reach Equilibrium, Defend the Dwarven District, Lost in the Park,
	/// The Forbidden Sequence, Enter the Lost City. Events the engine does not raise (hand full/empty, hero Attack gain,
	/// Discover) come through small hooks in HandZone, ATK.Apply and Choose.
	/// </summary>
	internal static class QuestCardsGen
	{
		private static readonly string[] UngoroRewards =
		{
			"UNG_028t", "UNG_067t1", "UNG_116t", "UNG_829t1", "UNG_920t1", "UNG_934t1", "UNG_940t8", "UNG_942t", "UNG_954t1"
		};

		/// <summary>Takes the finished quest out of the zone (no progress events of the reward can reach it).</summary>
		private static void Finish(Controller c, Spell quest)
		{
			quest.ActivatedTrigger?.Remove();
			quest.ActivatedTrigger = null;
			c.SecretZone.Remove(quest);
			quest[GameTag.REVEALED] = 1;
			c.GraveyardZone.Add(quest);
		}

		private static ISimpleTask GiveCard(string id) => new CustomTask((g, c, s, t, st) =>
			M.AddCopy(c, s, Cards.FromId(id)));

		// ---------------- hooks ----------------

		/// <summary>END_017: called by HandZone after every Add and Remove.</summary>
		internal static void OnHandChanged(Controller c)
		{
			Spell quest = c.SecretZone.Quest;
			if (quest == null || quest.Card.Id != "END_017")
				return;
			if (quest.QuestProgress == 0 && c.HandZone.IsFull)
				quest.QuestProgress = 1;
			else if (quest.QuestProgress == 1 && c.HandZone.Count == 0)
			{
				quest.QuestProgress = 2;
				Finish(c, quest);
				ISimpleTask reward = GiveCard("END_017t");
				c.Game.TaskQueue.Enqueue(reward, c, quest, null);
			}
		}

		/// <summary>SW_428: called by ATK.Apply when a hero gains Attack (steps count the gain, the loss does not).</summary>
		internal static void OnHeroAttackGain(Hero hero, int amount)
		{
			Controller c = hero.Controller;
			Spell quest = c.SecretZone.Quest;
			if (quest == null || amount <= 0)
				return;
			switch (quest.Card.Id)
			{
				case "SW_428":
					M.QuestlineProgress(c.Game, c, quest, amount, "SW_428t", new ArmorTask(5));
					break;
				case "SW_428t":
					M.QuestlineProgress(c.Game, c, quest, amount, "SW_428t2",
						ComplexTask.Create(new ArmorTask(5), new DrawTask(1)));
					break;
				case "SW_428t2":
					M.QuestlineProgress(c.Game, c, quest, amount, null, GiveCard("SW_428t4"));
					break;
			}
		}

		/// <summary>Discover sources that carry DISCOVER only as a referenced tag in the snapshot (GDB_874).</summary>
		internal static bool IsDiscoverSource(IPlayable source) => source.Card.Id == "GDB_874e";

		/// <summary>TLC_460: a Discover was picked (Choose.ChoicePick, deck Discovers).</summary>
		internal static void OnDiscover(Game g, Controller c)
		{
			c[BananaCardsGen.DiscoveredThisGame]++;   // Alien Encounters (GDB_237)
			if (c.SecretZone.Quest is Spell quest && quest.Card.Id == "TLC_460")
				new QuestProgressTask("TLC_460t").Process(g, c, quest, null);
		}

		/// <summary>
		/// The Origin Stone (TLC_460t): after a Discover it plays the other options and loses 1 Durability.
		/// Called by Choose.ChoicePick once the pick is done; Discovers from the deck keep their options aside.
		/// </summary>
		internal static void PlayOtherOptions(Game g, Controller c, Choice finished, int pickedId)
		{
			Weapon stone = c.Hero.Weapon;
			if (stone == null || stone.Card.Id != "TLC_460t")
				return;
			new DamageWeaponTask(false).Process(g, c, stone, null);
			foreach (int id in finished.Choices.Where(i => i != pickedId).ToArray())
			{
				if (!g.IdEntityDic.TryGetValue(id, out IPlayable option) || option.Zone?.Type != Zone.SETASIDE)
					continue;
				switch (option)
				{
					case Spell spell:
						ICharacter target = spell.Card.MustHaveTargetToPlay ? ((Playable)spell).GetRandomValidTarget() : null;
						Generic.RemoveFromZone(c, spell);
						if (spell.Card.MustHaveTargetToPlay && target == null)
						{
							c.GraveyardZone.Add(spell);
							break;
						}
						g.TaskQueue.StartEvent();
						Generic.CastSpell.Invoke(c, g, spell, target, 0);
						g.TaskQueue.EndEvent();
						break;
					case Minion minion when !c.BoardZone.IsFull:
						Generic.RemoveFromZone(c, minion);
						Generic.SummonBlock.Invoke(g, minion, -1, stone);
						break;
				}
			}
		}

		// ---------------- TLC_817 ----------------

		private const int HolySchool = 5;
		private const int ShadowSchool = 6;

		/// <summary>One line of Reach Equilibrium: progress by one, the half is the reward (both halves in hand merge).</summary>
		private static void Line(Game g, Controller c, Spell quest, GameTag counter, string half, string otherHalf)
		{
			if (quest[counter] >= 4)
				return;
			quest[counter]++;
			quest.QuestProgress = quest[M.QuestData] + quest[M.QuestData2];
			if (quest[counter] < 4)
				return;

			IPlayable other = c.HandZone.FirstOrDefault(p => p.Card.Id == otherHalf);
			if (other != null)
			{
				Generic.RemoveFromZone(c, other);
				c.SetasideZone.Add(other);
				M.AddCopy(c, quest, Cards.FromId("TLC_817t5"));
			}
			else
				M.AddCopy(c, quest, Cards.FromId(half));

			if (quest[M.QuestData] >= 4 && quest[M.QuestData2] >= 4)
				Finish(c, quest);
		}

		internal static void AddAll(IDictionary<string, CardDef> cards)
		{
			// [END_017] Battle at the End Time - Quest: Fill your hand, then empty it. Reward: Tick and Tock.
			// The steps are raised by HandZone (OnHandChanged); the quest itself carries no trigger.
			cards["END_017"] = new CardDef();
			// [END_017t] Tick and Tock - Battlecry: Draw until your hand is full. Deathrattle: Empty the opponent's hand.
			cards["END_017t"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					// no fatigue loop: the draw stops with the deck (unknown on the server)
					while (!c.HandZone.IsFull && !c.DeckZone.IsEmpty)
						if (Generic.Draw(c) == null) // nothing is drawn once a hero is dying
							break;
				}),
				DeathrattleTask = new CustomTask((g, c, s, t, st) =>
				{
					foreach (IPlayable card in c.Opponent.HandZone.ToArray())
					{
						Generic.RemoveFromZone(c.Opponent, card);
						c.Opponent.GraveyardZone.Add(card);
					}
				})
			});

			// [TLC_817] Reach Equilibrium - Quest: Cast 4 Holy spells. Reward: Life's Breath.
			//                               Quest: Cast 4 Shadow spells. Reward: Death's Touch.
			// One entity keeps both lines (progress in QuestData / QuestData2); the server holds two objects, the
			// The slot remains occupied until both lines complete.
			cards["TLC_817"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_CAST)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((g, c, s, t, st) =>
					{
						if (!(s is Spell quest) || t == null || t == quest || quest.Zone != c.SecretZone)
							return;
						int school = t.Card[GameTag.SPELL_SCHOOL];
						if (school == HolySchool)
							Line(g, c, quest, M.QuestData, "TLC_817t3", "TLC_817t4");
						else if (school == ShadowSchool)
							Line(g, c, quest, M.QuestData2, "TLC_817t4", "TLC_817t3");
					})
				}
			});
			cards["TLC_817t"] = new CardDef();
			cards["TLC_817t2"] = new CardDef();
			// [TLC_817t3] Sol'etos, Life's Breath - Taunt. Battlecry: Summon a copy of this.
			cards["TLC_817t3"] = new CardDef(new Power { PowerTask = new SummonCopyTask(EntityType.SOURCE) });
			// [TLC_817t4] Death's Touch - Reborn. Deathrattle: Deal 5 damage to a random enemy.
			cards["TLC_817t4"] = new CardDef(new Power
			{
				DeathrattleTask = ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 5)
			});
			// [TLC_817t5] Cycle's Rebirth - both together.
			cards["TLC_817t5"] = new CardDef(new Power
			{
				PowerTask = new SummonCopyTask(EntityType.SOURCE),
				DeathrattleTask = ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 5)
			});

			// [SW_322] Defend the Dwarven District - Questline: Deal damage with 3 spells. A spell is one step however
			// many targets it hits (the server stores the spell as the step's data).
			cards["SW_322"] = DamageStage("SW_322t", new CustomTask((g, c, s, t, st) =>
				Generic.AddEnchantmentBlock(g, Cards.FromId("SW_322e3"), (IPlayable)s, c)));
			cards["SW_322t"] = DamageStage("SW_322t2", new CustomTask((g, c, s, t, st) =>
				Generic.AddEnchantmentBlock(g, Cards.FromId("SW_322e"), (IPlayable)s, c.Hero.HeroPower)));
			cards["SW_322t2"] = DamageStage(null, GiveCard("SW_322t4"));
			// [SW_322e3] Your Hero Power can target minions (the CardPlayTestHelper tag of DRG_253).
			cards["SW_322e3"] = new CardDef(new Power
			{
				Aura = new Aura(AuraType.CONTROLLER, new Effect(GameTag.STEADY_SHOT_CAN_TARGET, EffectOperator.SET, 1))
			});
			// [SW_322e] Set the Cost of your Hero Power to (0).
			cards["SW_322e"] = new CardDef(new Power { Enchant = new Enchant(Effects.SetCost(0)) });
			// [SW_322t4] Tavish, Master Marksman - Battlecry: For the rest of the game, spells you cast refresh your Hero Power.
			cards["SW_322t4"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
					Generic.AddEnchantmentBlock(g, Cards.FromId("SW_322e2"), (IPlayable)s, c))
			});
			cards["SW_322e2"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_CAST)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((g, c, s, t, st) => c.Hero.HeroPower.IsExhausted = false)
				}
			});

			// [SW_428] Lost in the Park - Questline: Gain 4 Attack with your hero (stages are driven by OnHeroAttackGain).
			cards["SW_428"] = new CardDef();
			cards["SW_428t"] = new CardDef();
			cards["SW_428t2"] = new CardDef();
			// [SW_428t4] Guff the Tough - Taunt. Battlecry: +8 Attack to your hero this turn. Gain 8 Armor.
			cards["SW_428t4"] = new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(new AddEnchantmentTask("SW_428t4e", EntityType.HERO), new ArmorTask(8))
			});
			cards["SW_428t4e"] = new CardDef(new Power { Enchant = new Enchant(Effects.Attack_N(8)) });

			// [TLC_460] The Forbidden Sequence - Quest: Discover 8 cards (OnDiscover).
			cards["TLC_460"] = new CardDef();
			cards["TLC_460t"] = new CardDef();

			// [TLC_602] Enter the Lost City - Quest: Survive 10 turns. Starts counting at the next turn.
			cards["TLC_602"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_START) { SingleTask = new QuestProgressTask("TLC_602t") }
			});
			// [TLC_602t] Latorvius, Gaze of the City - Battlecry: Get 2 random Journey to Un'Goro Quest Rewards.
			// Shuffle the rest into your deck.
			cards["TLC_602t"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					var pool = UngoroRewards.ToList();
					g.OnRandomHappened(true);
					for (int i = 0; i < 2; i++)
					{
						string id = M74.RandomOf(g, pool);
						pool.Remove(id);
						M.AddCopy(c, s, Cards.FromId(id));
					}
					foreach (string id in pool)
						Generic.ShuffleIntoDeck.Invoke(c, s, Entity.FromCard(c, Cards.FromId(id)));
				})
			});
		}

		/// <summary>A questline stage of "deal damage with N spells": one spell is one step.</summary>
		private static CardDef DamageStage(string next, ISimpleTask reward) => new CardDef(new Power
		{
			Trigger = new Trigger(TriggerType.DEAL_DAMAGE)
			{
				TriggerSource = TriggerSource.FRIENDLY,
				SingleTask = new CustomTask((g, c, s, t, st) =>
				{
					if (!(s is Spell quest) || !(t is Spell cast) || quest[M.QuestData] == cast.Id)
						return;
					quest[M.QuestData] = cast.Id;
					M.QuestlineProgress(g, c, quest, 1, next, reward);
				})
			}
		});
	}
}
