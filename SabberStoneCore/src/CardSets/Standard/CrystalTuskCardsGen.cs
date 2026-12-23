// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using M64 = SabberStoneCore.CardSets.Standard.EmeraldDreamMechanics;
using M85 = SabberStoneCore.CardSets.Standard.BreakingOutMechanics;
using M86 = SabberStoneCore.CardSets.Standard.CataclysmMechanics;

namespace SabberStoneCore.CardSets.Standard
{
	/// <summary>Simple damage, draw, summon and trigger cards.</summary>
	internal static class CrystalTuskCardsGen
	{
		private const int Shadow = 6;   // SPELL_SCHOOL

		internal static void AddAll(IDictionary<string, CardDef> cards)
		{
			// [DINO_408] Crystal Tusk - Battlecry: Shuffle the left-most card in your hand into your deck. Deathrattle: Draw 2 cards.
			cards["DINO_408"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					IPlayable left = c.HandZone.FirstOrDefault();
					if (left == null || c.DeckZone.IsFull)
						return;
					c.HandZone.Remove(left);
					c.DeckZone.Add(left);
					c.DeckZone.Shuffle();
				}),
				DeathrattleTask = new CustomTask((g, c, s, t, st) =>
				{
					Generic.Draw(c);
					Generic.Draw(c);
				})
			});

			// [EDR_522] Mimicry - Your opponent draws 2 cards. You get copies of them.
			cards["EDR_522"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					for (int i = 0; i < 2; i++)
					{
						IPlayable drawn = Generic.Draw(c.Opponent);
						if (drawn != null)
							M85.AddToHand(c, s, drawn.Card);
					}
				})
			});

			// [FIR_958] Tindral Sageswift - Deathrattle: Deal 1 damage to all enemies. If it's your opponent's turn, deal 4 damage instead.
			cards["FIR_958"] = new CardDef(new Power
			{
				DeathrattleTask = new CustomTask((g, c, s, t, st) =>
				{
					int amount = g.CurrentPlayer == c.Opponent ? 4 : 1;
					foreach (ICharacter enemy in M85.Enemies(c))
						M85.Hit(s, enemy, amount, false);
				})
			});

			// Starship pieces: keywords come from the card; the ship copies them on launch.
			// The launch applies the piece enchantment (StarshipMechanics.OnPieceDied), so it needs a Power.
			cards["GDB_105"] = new CardDef();
			cards["GDB_105e"] = new CardDef(new Power());
			cards["GDB_101"] = new CardDef();
			cards["GDB_101e"] = new CardDef(new Power());

			// [MIS_107] Malfunction - Deal $3 damage split among all enemy minions. If your deck has no minions, deal $3 more.
			cards["MIS_107"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					int pings = c.DeckZone.Any(p => p.Card.Type == CardType.MINION) ? 3 : 6;
					for (int i = 0; i < pings; i++)
					{
						List<Minion> enemies = M85.EnemyMinions(c);
						if (enemies.Count == 0)
							return;
						g.OnRandomHappened(enemies.Count > 1);
						M85.Hit(s, enemies[g.Random.Next(enemies.Count)], 1, false);
					}
				})
			});

			// [MIS_314] Building-Block Golem - Rush. Deathrattle: Summon three random 1-Cost minions.
			cards["MIS_314"] = new CardDef(new Power
			{
				DeathrattleTask = new CustomTask((g, c, s, t, st) =>
				{
					for (int i = 0; i < 3; i++)
						M85.Summon(g, c, s, M85.RandomMinionOfCost(g, 1));
				})
			});

			// [TID_708] Polymorph: Jellyfish - Transform a minion into a 4/1 Jellyfish with Spell Damage +2.
			cards["TID_708"] = new CardDef(new Dictionary<PlayReq, int>
			{
				{ PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
			}, new Power
			{
				// Replays: the token arrives with Spell Damage +1 and the card raises it to +2.
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (!(t is Minion target))
						return;
					new TransformTask("TID_708t", EntityType.TARGET).Process(g, c, s, target);
					target[GameTag.SPELLPOWER] = 2;
				})
			});
			cards["TID_708t"] = new CardDef();

			// [TIME_054] Time Skipper - At the end of each player's turn, give them a Coin.
			cards["TIME_054"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_END)
				{
					EitherTurn = true,
					SingleTask = new CustomTask((g, c, s, t, st) => M86.AddCoin(g.CurrentPlayer, s))
				}
			});

			// [TIME_216] Nascent Bolt - Deal $5 damage to a minion. If it survives, draw 2 cards.
			cards["TIME_216"] = new CardDef(new Dictionary<PlayReq, int>
			{
				{ PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
			}, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (!(t is Minion target))
						return;
					M85.Hit(s, target, 5);
					if (target.Health > 0 && !target.ToBeDestroyed)
					{
						Generic.Draw(c);
						Generic.Draw(c);
					}
				})
			});

			// [TIME_427] Cleansing Lightspawn - Lifesteal. Battlecry: Deal damage to an enemy minion equal to this minion's Health.
			cards["TIME_427"] = new CardDef(new Dictionary<PlayReq, int>
			{
				{ PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
			}, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (s is Minion lightspawn && t is Minion target)
						M85.Hit(s, target, lightspawn.Health, false);
				})
			});

			// [TIME_601] Arrow Retriever - Battlecry: Draw until you have 3 cards.
			cards["TIME_601"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					while (c.HandZone.Count < 3 && c.DeckZone.Count > 0)
						if (Generic.Draw(c) == null) // nothing is drawn once a hero is dying
							break;
				})
			});

			// [TLC_519] Ambush Predators - Summon a 1/1 Spitter with Stealth and Poisonous. Kindred: Do it again.
			cards["TLC_519"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					int count = M64.KindredCount(c, ((IPlayable)s).Card);
					for (int i = 0; i < 1 + count; i++)
						M85.Summon(g, c, s, Cards.FromId("TLC_519t"));
				})
			});
			cards["TLC_519t"] = new CardDef();

			// [CORE_RLK_814] Crystalsmith Cultist - Battlecry: If you're holding a Shadow spell, gain +1/+1.
			cards["CORE_RLK_814"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (c.HandZone.Any(p => p.Card.Type == CardType.SPELL && p.Card[GameTag.SPELL_SCHOOL] == Shadow))
						Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_814e"), (IPlayable)s, (IPlayable)s);
				})
			});

			// [EDR_815] Corpse Flower - After your opponent summons a minion, spend 2 Corpses to deal 3 damage to it.
			cards["EDR_815"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_SUMMON)
				{
					TriggerSource = TriggerSource.ENEMY,
					SingleTask = new CustomTask((g, c, s, t, st) =>
					{
						if (t is Minion summoned && M85.Alive(summoned) && c.TrySpendCorpses(2))
							M85.Hit(s, summoned, 3, false);
					})
				}
			});
		}
	}
}
