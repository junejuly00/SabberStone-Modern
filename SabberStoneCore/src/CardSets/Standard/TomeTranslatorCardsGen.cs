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
using D = SabberStoneCore.CardSets.Standard.WhirlingBladesCardsGen;
using L = SabberStoneCore.CardSets.Standard.LocationMechanics;
using M63 = SabberStoneCore.CardSets.Standard.GoldwingMinionsCardsGen;
using M64 = SabberStoneCore.CardSets.Standard.EmeraldDreamMechanics;
using M69 = SabberStoneCore.CardSets.Standard.CardEventCounters;
using M74 = SabberStoneCore.CardSets.Standard.StrangeEnergyMinionsCardsGen;
using M85 = SabberStoneCore.CardSets.Standard.BreakingOutMechanics;

namespace SabberStoneCore.CardSets.Standard
{
	/// <summary>
	/// Hard queue, family F: copies, guesses, deciphering, either-side play and two Lost City quests.
	/// Rules from the card text and replays.
	/// </summary>
	internal static class TomeTranslatorCardsGen
	{
		/// <summary>Suspicious Alchemist (REV_000e): the three offered spells and the pick (asset ids).</summary>
		private const GameTag Offer1 = (GameTag)103020;
		private const GameTag Offer2 = (GameTag)103021;
		private const GameTag Offer3 = (GameTag)103022;
		private const GameTag Chosen = (GameTag)103023;

		/// <summary>Tome Translator: own turns started in the hand.</summary>
		private const GameTag DecipherTurns = (GameTag)103024;

		/// <summary>Mok'Nathal Lion (BT_212e): asset id of the copied Deathrattle, and whether an enchantment carried it.</summary>
		private const GameTag CopiedDeathrattle = (GameTag)126101;
		private const GameTag CopiedFromEnchantment = (GameTag)126102;

		/// <summary>Spirit of the Mountain: one quest tag per counted minion type (TypeSeen + race value).</summary>
		private const int TypeSeen = 103100;

		private static readonly string[] Translations = { "BE_327t", "BE_327t1", "BE_327t2", "BE_327t3" };

		private static readonly Race[] MinionTypes = Enum.GetValues(typeof(Race)).Cast<Race>()
			.Where(r => r != Race.INVALID && r != Race.ALL).ToArray();

		private static Card[] AdaptCards() =>
			Cards.All.Where(p => p.Id.StartsWith("UNG_999t") && p.Type == CardType.SPELL).ToArray();

		private static bool IsSpell(Card p) => p.Type == CardType.SPELL;

		private static bool Alive(Minion m) => !(m is Location) && M85.Alive(m);

		private static List<Minion> Adjacent(Minion m)
		{
			var result = new List<Minion>();
			if (m.Zone?.Type != Zone.PLAY)
				return result;
			Minion[] board = m.Controller.BoardZone.GetAll();
			int i = Array.IndexOf(board, m);
			if (i > 0 && Alive(board[i - 1]))
				result.Add(board[i - 1]);
			if (i >= 0 && i + 1 < board.Length && Alive(board[i + 1]))
				result.Add(board[i + 1]);
			return result;
		}

		private static Enchantment LastEnchant(Controller c, string id) =>
			c.AppliedEnchantments?.LastOrDefault(e => e.Card.Id == id);

		internal static CardDef Suspicious(Func<Card, bool> filter) => new CardDef(new Power
		{
			PowerTask = new CustomTask((g, c, s, t, st) =>
			{
				Card[] offers = M64.DiscoverChoices(g, c, filter);
				if (offers.Length == 0) return;
				M74.Enchant(g, s, c, "REV_000e");
				Enchantment mystery = LastEnchant(c, "REV_000e");
				if (mystery != null)
				{
					mystery[Offer1] = offers[0].AssetId;
					mystery[Offer2] = offers.Length > 1 ? offers[1].AssetId : 0;
					mystery[Offer3] = offers.Length > 2 ? offers[2].AssetId : 0;
				}
				int mysteryId = mystery?.Id ?? 0;
				g.OnRandomHappened(true);
				Generic.CreateChoiceCards.Invoke(c, s, null, ChoiceType.GENERAL, ChoiceAction.HAND, offers,
					new CustomTask((g2, c2, s2, t2, st2) =>
					{
						if (t2 != null && g2.IdEntityDic.TryGetValue(mysteryId, out IPlayable e))
							e[Chosen] = t2.Card.AssetId;
					}));
			})
		});

		/// <summary>Reanimate the Terror (TLC_433): Controller.SpendCorpses reports every spend.</summary>
		internal static void OnCorpsesSpent(Controller c, int amount)
		{
			if (amount <= 0 || !(c.SecretZone.Quest is Spell quest) || quest.Card.Id != "TLC_433")
				return;
			new QuestProgressTask(new CustomTask((g, c2, s, t, st) => M64.AddCopy(c2, s, Cards.FromId("TLC_433t"))),
				(q, p) => amount).Process(c.Game, c, quest, null);
		}

		internal static void AddAll(IDictionary<string, CardDef> cards)
		{
			// [RLK_608] Asvedon, the Grandshield - Taunt. Battlecry: Cast a copy of the last spell your opponent played.
			cards["RLK_608"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					Card last = c.Opponent.PlayHistory.Where(e => e.SourceController == c.Opponent.PlayerId &&
						e.SourceCard?.Type == CardType.SPELL).Select(e => e.SourceCard).LastOrDefault();
					if (last != null)
						M69.Recast(g, c, s, last, false);
				})
			});

			// [JAIL_461] Disguised Executioner - Can be played on either side. Battlecry: Destroy a random adjacent
			// minion (on the side it was played on).
			cards["JAIL_461"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					D.PutMarker((IPlayable)s);
					List<Minion> next = Adjacent((Minion)s);
					if (next.Count == 0)
						return;
					M74.RandomOf(g, next).Destroy();
				})
			});

			// [BT_212] Mok'Nathal Lion - Rush. Battlecry: Choose a friendly minion. Gain a copy of its Deathrattle.
			// One BT_212e per Deathrattle of the target (its card and its enchantments); each runs that Deathrattle.
			cards["BT_212"] = new CardDef(new Dictionary<PlayReq, int>
			{
				{ PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 },
				{ PlayReq.REQ_TARGET_WITH_DEATHRATTLE, 0 }
			}, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (!(t is Minion target) || !(s is Minion lion))
						return;
					var sources = new List<(Card card, Enchantment stored)>();
					if (target.Card.Power?.DeathrattleTask != null)
						sources.Add((target.Card, null));
					if (target.AppliedEnchantments != null)
						sources.AddRange(target.AppliedEnchantments.Where(e => e.Power?.DeathrattleTask != null).Select(e => (e.Card, e)));
					foreach ((Card card, Enchantment stored) in sources)
					{
						M74.Enchant(g, s, lion, "BT_212e");
						Enchantment copy = lion.AppliedEnchantments.Last();
						// An enchantment's Deathrattle reads what it stored (the minion Carnivorous Cube ate).
						if (stored != null)
							copy.CopyStoredData(stored);
						copy[CopiedDeathrattle] = card.AssetId;
						copy[CopiedFromEnchantment] = stored != null ? 1 : 0;
					}
					if (sources.Count > 0)
						lion.HasDeathrattle = true;
				})
			});
			cards["BT_212e"] = new CardDef(new Power
			{
				DeathrattleTask = new CustomTask((g, c, s, t, st) =>
				{
					if (!(t is Enchantment e) || e[CopiedDeathrattle] <= 0)
						return;
					Cards.FromAssetId(e[CopiedDeathrattle])?.Power?.DeathrattleTask?.Process(g, c, s,
						e[CopiedFromEnchantment] > 0 ? e : null);
				})
			});

			// [BT_198] Soul Mirror - Summon copies of enemy minions. They attack their copies.
			// All copies are summoned first, then each attacks its original; deaths resolve after the last attack.
			cards["BT_198"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					var pairs = new List<(Minion copy, Minion original)>();
					foreach (Minion original in c.Opponent.BoardZone.GetAll().Where(Alive).ToArray())
					{
						if (c.BoardZone.IsFull)
							break;
						Minion[] before = c.BoardZone.GetAll();
						new SummonCopyTask(EntityType.TARGET).Process(g, c, s, original);
						Minion copy = c.BoardZone.GetAll().Except(before).FirstOrDefault();
						if (copy != null)
							pairs.Add((copy, original));
					}
					foreach ((Minion copy, Minion original) in pairs)
						if (Alive(copy) && Alive(original))
							Generic.AttackBlock.Invoke(c, copy, original, true, true);
					g.DeathProcessingAndAuraUpdate();
				})
			});

			// [MIS_006] Toysnatching Geist - Gigantify. Battlecry: Discover an Undead. Reduce its Cost by this minion's
			// Attack. [MIS_006t] is the Gigantic form with the same Battlecry.
			ISimpleTask geist = M63.Discover(p => p.Type == CardType.MINION && p.IsRace(Race.UNDEAD),
				afterPick: new CustomTask((g, c, s, t, st) =>
				{
					int attack = (s as Minion)?.AttackDamage ?? 0;
					if (t != null && attack > 0)
						M74.Enchant(g, s, t, "MIS_006e1", attack);
				}));
			cards["MIS_006"] = new CardDef(new Power { PowerTask = geist });
			cards["MIS_006t"] = new CardDef(new Power { PowerTask = geist });
			cards["MIS_006e1"] = new CardDef(new Power
			{
				Enchant = new Enchant(Effects.ReduceCost(0)) { UseScriptTag = true }
			});

			// [BE_327] Tome Translator - Battlecry: ??? (Deciphers in 2 turns.) Replay: at the start of the owner's
			// second turn in the hand it changes into one of the four translations.
			cards["BE_327"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_START)
				{
					TriggerActivation = TriggerActivation.HAND,
					SingleTask = new CustomTask((g, c, s, t, st) =>
					{
						if (g.CurrentPlayer != c || !(s is IPlayable tome) || tome.Zone?.Type != Zone.HAND)
							return;
						tome[DecipherTurns]++;
						tome[GameTag.TAG_SCRIPT_DATA_NUM_1] = Math.Max(0, 2 - tome[DecipherTurns]);
						if (tome[DecipherTurns] < 2)
							return;
						g.OnRandomHappened(true);
						Generic.ChangeEntityBlock.Invoke(c, tome, Cards.FromId(Translations[g.Random.Next(Translations.Length)]), false);
					})
				}
			});
			// [BE_327t] Summon two random 2-Cost Deathrattle minions.
			cards["BE_327t"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					for (int i = 0; i < 2; i++)
						M63.Summon(g, c, s, M63.RandomCard(g, p => p.Type == CardType.MINION && p.Cost == 2 && p[GameTag.DEATHRATTLE] > 0));
				})
			});
			// [BE_327t1] The next spell you cast this turn costs (4) less.
			cards["BE_327t1"] = new CardDef(new Power
			{
				PowerTask = new AddEnchantmentTask("BE_327te", EntityType.CONTROLLER)
			});
			var spellInHand = new SelfCondition(p => p.Card.Type == CardType.SPELL);
			cards["BE_327te"] = new CardDef(new Power
			{
				Enchant = new Enchant { IsOneTurnEffect = true },
				Aura = new Aura(AuraType.HAND, Effects.ReduceCost(4))
				{
					Condition = spellInHand,
					RemoveTrigger = (TriggerType.PLAY_CARD, spellInHand)
				}
			});
			// [BE_327t2] Deal 6 damage randomly split among all other minions.
			cards["BE_327t2"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					for (int i = 0; i < 6; i++)
					{
						List<Minion> pool = c.BoardZone.GetAll().Concat(c.Opponent.BoardZone.GetAll())
							.Where(m => m != s && Alive(m)).ToList();
						if (pool.Count == 0)
							break;
						M85.Hit(s, M74.RandomOf(g, pool), 1, false);
					}
				})
			});
			// [BE_327t3] Gain the stats of a random adjacent minion (BE_327te2: Attack and Health as two numbers).
			cards["BE_327t3"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					List<Minion> next = Adjacent((Minion)s);
					if (next.Count == 0)
						return;
					Minion donor = M74.RandomOf(g, next);
					Generic.AddEnchantmentBlock(g, Cards.FromId("BE_327te2"), (IPlayable)s, s, donor.AttackDamage, donor.Health);
				})
			});
			cards["BE_327te2"] = new CardDef(new Power
			{
				Enchant = new Enchant(Effects.Attack_N(0), Effects.Health_N(0)) { UseScriptTag = true }
			});

			// [REV_000] Suspicious Alchemist - Battlecry: Discover a spell. If your opponent guesses your choice, they
			// get a copy. Replay: REV_000e keeps the three options; at the start of the opponent's turn they pick one
			// of the same three cards.
			cards["REV_000"] = Suspicious(IsSpell);
			cards["REV_000e"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_START)
				{
					TriggerSource = TriggerSource.ALL,
					EitherTurn = true,
					SingleTask = new CustomTask((g, c, s, t, st) =>
					{
						if (!(s is Enchantment mystery) || g.CurrentPlayer != c.Opponent)
							return;
						int chosen = mystery[Chosen];
						// An enchantment can never be a Discover offer; the asset-id round-trip may
						// resolve to one on a collision, and Entity.FromCard rejects that type.
						Card[] offers = new[] { mystery[Offer1], mystery[Offer2], mystery[Offer3] }
							.Where(id => id > 0).Select(Cards.FromAssetId)
							.Where(card => card != null && card.Type != CardType.ENCHANTMENT).ToArray();
						mystery.Remove();
						if (chosen == 0 || offers.Length == 0)
							return;
						Generic.CreateChoiceCards.Invoke(c.Opponent, mystery, null, ChoiceType.GENERAL, ChoiceAction.STACK, offers,
							new CustomTask((g2, c2, s2, t2, st2) =>
							{
								if (t2 != null && t2.Card.AssetId == chosen)
									M64.AddCopy(c2, s2, t2.Card);
							}));
					})
				}
			});

			// [TLC_433] Reanimate the Terror - Quest: Spend 15 Corpses. Reward: Tyrax, Bone Terror.
			// Progress comes from Controller.SpendCorpses (OnCorpsesSpent).
			cards["TLC_433"] = new CardDef();
			// [TLC_433t] Tyrax, Bone Terror - Deathrattle: Open Terror's Grave.
			cards["TLC_433t"] = new CardDef(new Power
			{
				DeathrattleTask = new SummonTask("TLC_433t2", SummonSide.DEATHRATTLE)
			});
			// [TLC_433t2] Terror's Grave - (Location) Deal 4 damage. Deathrattle: Resummon Tyrax, Bone Terror.
			L.Targets("TLC_433t2", L.IsCharacter);
			cards["TLC_433t2"] = new CardDef(new Power
			{
				PowerTask = new DamageTask(4, EntityType.TARGET),
				DeathrattleTask = new SummonTask("TLC_433t", SummonSide.DEATHRATTLE)
			});

			// [TLC_229] Spirit of the Mountain - Quest: Play 6 minions of unique types. Reward: Ashalon.
			// A minion counts when it has a type not counted yet; one new type is counted per minion.
			cards["TLC_229"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.PLAY_MINION)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((g, c, s, t, st) =>
					{
						if (!(s is Spell quest) || quest.Zone != c.SecretZone || !(t is Minion played))
							return;
						Race fresh = MinionTypes.FirstOrDefault(r => played.Card.IsRace(r) && quest[(GameTag)(TypeSeen + (int)r)] == 0);
						if (fresh == Race.INVALID)
							return;
						quest[(GameTag)(TypeSeen + (int)fresh)] = 1;
						new QuestProgressTask("TLC_229t14").Process(g, c, quest, played);
					})
				}
			});
			// [TLC_229t14] Ashalon, Ridge Guardian - Rush. Battlecry: Adapt twice. For the rest of the game, give minions
			// you play those Adaptations (TLC_229t14e on the player keeps the two picks).
			cards["TLC_229t14"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					M74.Enchant(g, s, c, "TLC_229t14e");
					int evolutionId = LastEnchant(c, "TLC_229t14e")?.Id ?? 0;
					var record = new CustomTask((g2, c2, s2, t2, st2) =>
					{
						if (t2 == null || !g2.IdEntityDic.TryGetValue(evolutionId, out IPlayable e))
							return;
						if (e[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0)
							e[GameTag.TAG_SCRIPT_DATA_NUM_1] = t2.Card.AssetId;
						else
							e[GameTag.TAG_SCRIPT_DATA_NUM_2] = t2.Card.AssetId;
					});
					Card[] pool = AdaptCards();
					for (int i = 0; i < 2; i++)
					{
						Card[] offers = DiscoverTask.GetChoices(new[] { pool }, 3, g.Random);
						g.OnRandomHappened(true);
						Generic.CreateChoiceCards.Invoke(c, s, new List<IPlayable> { (IPlayable)s }, ChoiceType.GENERAL,
							ChoiceAction.ADAPT, offers, record);
					}
				})
			});
			cards["TLC_229t14e"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.PLAY_MINION)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((g, c, s, t, st) =>
					{
						if (!(s is Enchantment evolution) || !(t is Minion played))
							return;
						foreach (int id in new[] { evolution[GameTag.TAG_SCRIPT_DATA_NUM_1], evolution[GameTag.TAG_SCRIPT_DATA_NUM_2] })
						{
							Card adapt = id > 0 ? Cards.FromAssetId(id) : null;
							if (adapt == null)
								continue;
							IPlayable cast = Entity.FromCard(c, adapt, null, c.SetasideZone);
							cast.ActivateTask(PowerActivation.POWER, played);
						}
					})
				}
			});
		}
	}
}
