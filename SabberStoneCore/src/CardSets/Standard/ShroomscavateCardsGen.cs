// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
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
using M71 = SabberStoneCore.CardSets.Standard.CoreMechanics;
using M85 = SabberStoneCore.CardSets.Standard.BreakingOutMechanics;
using P63 = SabberStoneCore.CardSets.Standard.GoldwingMinionsCardsGen;

namespace SabberStoneCore.CardSets.Standard
{
	/// <summary>
	/// Standard packs, Excavate, Titan side auras, persistent hand choices, Starships,
	/// forced end-of-turn effects, multi-choice Battlecries, Dragon states and Dark Gifts.
	/// The implementations follow recorded play where available and printed text otherwise.
	/// </summary>
	internal static class ShroomscavateCardsGen
	{
		private const int Shadow = 6;   // SPELL_SCHOOL tag value (SpellSchoolMetadata)

		internal static readonly Dictionary<PlayReq, int> TargetMinion = new Dictionary<PlayReq, int>
		{
			{ PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
		};

		internal static readonly Dictionary<PlayReq, int> EnemyMinionIfAvailable = new Dictionary<PlayReq, int>
		{
			{ PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
		};

		internal static void AddAll(IDictionary<string, CardDef> cards)
		{
			AddExcavate(cards);
			AddStarship(cards);
			AddHandCards(cards);
			AddOthers(cards);
			AddTitans(cards);
			AddStandardPack(cards);
		}

		// ------------------------------------------------------------------
		// Excavate
		// ------------------------------------------------------------------

		private static void AddExcavate(IDictionary<string, CardDef> cards)
		{
			// [DEEP_018] Shroomscavate - Give a minion Divine Shield. Excavate a treasure.
			cards["DEEP_018"] = new CardDef(TargetMinion, new Power
			{
				PowerTask = ComplexTask.Create(ComplexTask.DivineShield(EntityType.TARGET), new ExcavateTask())
			});

			// [WW_426] Blastmage Miner - Battlecry: Excavate a treasure. For each card in your hand, deal 1 damage to a
			// random enemy. Replay: the Excavate comes first, so the treasure is counted; every ping picks again.
			cards["WW_426"] = new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(new ExcavateTask(), new CustomTask((g, c, s, t, st) =>
				{
					int pings = c.HandZone.Count;
					for (int i = 0; i < pings; i++)
					{
						List<ICharacter> enemies = M85.Enemies(c);
						if (enemies.Count == 0)
							return;
						g.OnRandomHappened(enemies.Count > 1);
						M85.Hit(s, enemies[g.Random.Next(enemies.Count)], 1, false);
					}
				}))
			});

			// [WW_432] Reliquary Researcher - Battlecry: If you've Excavated twice, cast two random Mage Secrets.
			cards["WW_432"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (ExcavateMechanics.Total(c) < 2)
						return;
					for (int i = 0; i < 2; i++)
						g.TaskQueue.Enqueue(new CastRandomSpellTask(p => p.Class == CardClass.MAGE && p.IsSecret), c, s, null);
				})
			});

			// [WW_324] Pile of Bones - Deathrattle: The next time you Excavate, resummon this.
			// Replay: the Deathrattle puts WW_324e on the player; ExcavateMechanics.Excavate resummons one Pile per
			// enchantment (OnExcavated below) and removes it.
			cards["WW_324"] = new CardDef(new Power
			{
				// The pending resummons are a player counter: AddEnchantmentBlock creates no entity for a Power-less
				// enchantment when History is off, so WW_324e itself would be lost in games without history logging.
				DeathrattleTask = new CustomTask((g, c, s, t, st) => c[PendingPiles]++)
			});

			// [WW_375] Slagmaw the Slumbering - Dormant for 6 turns (DormantMechanics.StartingTurns); every Excavate
			// wakes it 2 turns sooner (OnExcavated). Rush and Taunt are its card keywords.
			cards["WW_375"] = new CardDef();
			cards["WW_324e"] = new CardDef();
		}

		/// <summary>After every Excavate of <paramref name="c"/>: Slagmaw wakes 2 turns sooner, Piles of Bones return.</summary>
		/// <summary>Player tag: Piles of Bones (WW_324) waiting for the next Excavate.</summary>
		internal const GameTag PendingPiles = (GameTag)97002;

		internal static void OnExcavated(Controller c, IPlayable source)
		{
			foreach (Minion slagmaw in c.BoardZone.GetAllIncludingDormant().Where(m => m.Card.Id == "WW_375").ToArray())
				for (int i = 0; i < 2; i++)
					DormantMechanics.Hasten(slagmaw);

			int piles = c[PendingPiles];
			c[PendingPiles] = 0;
			for (int i = 0; i < piles; i++)
			{
				if (!c.BoardZone.IsFull)
					Generic.SummonBlock(c.Game, (Minion)Entity.FromCard(c, Cards.FromId("WW_324")), -1, source);
			}
		}

		// ------------------------------------------------------------------
		// Starship
		// ------------------------------------------------------------------

		private static Trigger Spellburst(ISimpleTask task) => new Trigger(TriggerType.CAST_SPELL)
		{
			TriggerSource = TriggerSource.FRIENDLY,
			RemoveAfterTriggered = true,
			SingleTask = ComplexTask.Create(task, new SetGameTagTask(GameTag.SPELLBURST, 0, EntityType.SOURCE))
		};

		/// <summary>The same composition as BOT_286: a random friendly Deathrattle minion's Deathrattle.</summary>
		private static ISimpleTask RandomFriendlyDeathrattle => ComplexTask.Create(
			new IncludeTask(EntityType.MINIONS),
			new FilterStackTask(Conditions.SelfCondition.IsDeathrattleMinion),
			new RandomTask(1, EntityType.STACK),
			new ActivateDeathrattleTask(EntityType.STACK));

		/// <summary>The minion that owns the effect: the card itself, or the launched ship carrying the piece's enchantment.</summary>
		private static Minion Host(IEntity s) => s as Minion ?? (s as Enchantment)?.Target as Minion;

		private static Trigger SpecimenClaw => new Trigger(TriggerType.AFTER_PLAY_MINION)
		{
			TriggerSource = TriggerSource.ENEMY,
			SingleTask = new CustomTask((g, c, s, t, st) =>
			{
				Minion claw = Host(s);
				if (claw == null || !(t is Minion played) || claw.Zone != claw.Controller.BoardZone || claw.Untouchable ||
					claw.ToBeDestroyed || claw.Health <= 0 || played.Zone != played.Controller.BoardZone ||
					played.ToBeDestroyed || played.Health <= 0 || played.Untouchable)
					return;
				Generic.AttackBlock(claw.Controller, claw, played, true, false);
			})
		};

		private static void AddStarship(IDictionary<string, CardDef> cards)
		{
			// [GDB_106] Guiding Figure - Spellburst: Trigger a random friendly minion's Deathrattle. Starship Piece.
			// The piece enchantment carries the same Spellburst to the launched ship.
			cards["GDB_106"] = new CardDef(new Power { Trigger = Spellburst(RandomFriendlyDeathrattle) });
			cards["GDB_106e"] = new CardDef(new Power { Trigger = Spellburst(RandomFriendlyDeathrattle) });

			// [GDB_107] Specimen Claw - After your opponent plays a minion, attack it. Starship Piece.
			cards["GDB_107"] = new CardDef(new Power { Trigger = SpecimenClaw });
			cards["GDB_107e"] = new CardDef(new Power { Trigger = SpecimenClaw });

			// [GDB_120] The Exodar - Battlecry: If you're building a Starship, launch it and choose a Protocol!
			// Replay: the launch costs no mana; then a choice of the three protocols GDB_100a/b/c, the picked one acts
			// on the launched ship (no spell is cast).
			cards["GDB_120"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					Minion ship = StarshipMechanics.LaunchFree(c, StarshipMechanics.Construction(c));
					if (ship == null)
						return;
					Card[] protocols = { Cards.FromId("GDB_100a"), Cards.FromId("GDB_100b"), Cards.FromId("GDB_100c") };
					Generic.CreateChoiceCards.Invoke(c, s, new List<IPlayable> { ship }, ChoiceType.GENERAL,
						ChoiceAction.ADAPT, protocols, null);
				})
			});

			// The protocols, run on the ship (ADAPT choice: the target is the ship).
			// [GDB_100a] Emergency Repairs - Gain Armor equal to the Starship's Health, twice.
			cards["GDB_100a"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (!(t is Minion ship))
						return;
					for (int i = 0; i < 2; i++)
						c.Hero.GainArmor((IPlayable)s, ship.Health);
				})
			});
			// [GDB_100b] Offensive Formation - Deal damage equal to the Starship's Attack randomly split between all enemies.
			cards["GDB_100b"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (!(t is Minion ship))
						return;
					for (int i = 0; i < ship.AttackDamage; i++)
					{
						List<ICharacter> enemies = M85.Enemies(c);
						if (enemies.Count == 0)
							return;
						g.OnRandomHappened(enemies.Count > 1);
						M85.Hit(ship, enemies[g.Random.Next(enemies.Count)], 1, false);
					}
				})
			});
			// [GDB_100c] Crew Transport - Get copies of all of the Starship's Pieces. Set their Costs to (1).
			cards["GDB_100c"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (!(t is Minion ship))
						return;
					foreach (Card piece in StarshipMechanics.Pieces(ship))
					{
						if (c.HandZone.IsFull)
							return;
						IPlayable copy = Entity.FromCard(c, piece, new EntityData
						{
							[GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id
						});
						Generic.AddHandPhase.Invoke(c, copy);
						Effects.SetCost(1).ApplyTo(copy);
					}
				})
			});
		}

		// ------------------------------------------------------------------
		// Cards that change while in hand
		// ------------------------------------------------------------------

		/// <summary>Mirrex: after the opponent plays a minion, become a 3/4 copy of it that costs (3).</summary>
		private static Trigger MirrexTrigger(bool hand) => new Trigger(TriggerType.AFTER_PLAY_MINION)
		{
			TriggerSource = TriggerSource.ENEMY,
			TriggerActivation = hand ? TriggerActivation.HAND : TriggerActivation.PLAY,
			SingleTask = new CustomTask((g, c, s, t, st) =>
			{
				IPlayable mirrex = s is Enchantment e ? e.Target as IPlayable : s as IPlayable;
				if (mirrex == null || !(mirrex.Zone is HandZone) || !(t is Minion played))
					return;
				IPlayable copy = Generic.ChangeEntityBlock(c, mirrex, played.Card, true);
				Generic.AddEnchantmentBlock(g, Cards.FromId("DINO_407e2"), copy, copy);
				Generic.AddEnchantmentBlock(g, Cards.FromId("DINO_407e"), copy, copy);
			})
		};

		/// <summary>Ebyssian in hand: playing a Dragon turns it into the 12/12 Ebyssian (enchantments kept).</summary>
		private static Trigger EbyssianInHand => new Trigger(TriggerType.PLAY_MINION)
		{
			TriggerSource = TriggerSource.FRIENDLY,
			TriggerActivation = TriggerActivation.HAND,
			Condition = Conditions.SelfCondition.IsRace(Race.DRAGON),
			SingleTask = new CustomTask((g, c, s, t, st) =>
			{
				if (s is IPlayable ebyssian && ebyssian.Zone is HandZone && ebyssian.Card.Id == "CATA_553")
					Generic.UpgradeInHand(ebyssian, Cards.FromId("CATA_553t"));
			})
		};

		private static ISimpleTask DragonsHaveRush => new CustomTask((g, c, s, t, st) =>
			Generic.AddEnchantmentBlock(g, Cards.FromId("CATA_553e"), (IPlayable)s, c));

		private static void AddHandCards(IDictionary<string, CardDef> cards)
		{
			// [DINO_407] Mirrex, the Crystalline - While in your hand, this is a 3/4 copy of the last minion your
			// opponent played. Replay: the card becomes the minion (CHANGE_ENTITY), DINO_407e2 sets 3/4, DINO_407e sets
			// the Cost to (3) and keeps transforming; on the board the copy stays 3/4.
			cards["DINO_407"] = new CardDef(new Power { Trigger = MirrexTrigger(true) });
			cards["DINO_407e"] = new CardDef(new Power
			{
				// No RemoveWhenPlayed: a SET Cost cannot be reverted (IntAttr.Remove), and on the board it means nothing.
				Enchant = new Enchant(Effects.SetCost(3)),
				Trigger = MirrexTrigger(false)
			});
			cards["DINO_407e2"] = new CardDef(new Power { Enchant = new Enchant(Effects.SetAttack(3), Effects.SetMaxHealth(4)) });

			// [CATA_553] Ebyssian - Battlecry: Your Dragons have Rush this game. (While in hand, play a Dragon to
			// become a 12/12 Dragon!) Replay: CATA_553e on the player, CATA_553e2 Rush on every friendly Dragon.
			cards["CATA_553"] = new CardDef(new Power { PowerTask = DragonsHaveRush, Trigger = EbyssianInHand });
			cards["CATA_553t"] = new CardDef(new Power { PowerTask = DragonsHaveRush });
			cards["CATA_553e"] = new CardDef(new Power
			{
				Aura = new Aura(AuraType.BOARD, "CATA_553e2") { Condition = Conditions.SelfCondition.IsRace(Race.DRAGON) }
			});
			cards["CATA_553e2"] = new CardDef(new Power { Enchant = new Enchant(Effects.Rush) });

			// [CATA_615] Genn, Cursed King - While holding this, if the rest of your hand is all even or all odd,
			// transform into the 6/5 Worgen King. Checked after every death phase (AfterDeathPhase below).
			cards["CATA_615"] = new CardDef();
			// [CATA_615t] Genn, Worgen King - Battlecry: Upgrade your starting Hero Power. It costs (1).
			cards["CATA_615t"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					string upgraded = UpgradedHeroPower(c.Hero.HeroPower.Card.Id);
					if (upgraded != null)
						new ReplaceHeroPower(Cards.FromId(upgraded)).Process(g, c, s, null);
					Generic.AddEnchantmentBlock(g, Cards.FromId("CATA_615e"), (IPlayable)s, c.Hero.HeroPower);
				})
			});
			cards["CATA_615e"] = new CardDef(new Power { Enchant = new Enchant(Effects.SetCost(1)) });
			cards["HERO_10bp2"] = new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(new AddEnchantmentTask("CS2_017o", EntityType.HERO),
					new AddEnchantmentTask("CS2_017o", EntityType.HERO))
			});
			cards["HERO_11bp2"] = new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } },
				new Power { PowerTask = new SummonTask("HERO_11bp2t") });
			cards["HERO_11bp2t"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_END) { EitherTurn = true, SingleTask = new DestroyTask(EntityType.SOURCE) }
			});

			// [RLK_816] Sister Svalna - Battlecry: Permanently add a Vision of Darkness to your hand.
			cards["RLK_816"] = new CardDef(new Power { PowerTask = new AddCardTo("RLK_816t3", EntityType.HAND) });
			// [RLK_816t3] Vision of Darkness - Discover a Shadow spell. (This stays in your hand.) Replay: playing it puts
			// a new copy in the hand at its place before the Discover (BeforeSpellResolves below).
			cards["RLK_816t3"] = new CardDef(new Power
			{
				PowerTask = P63.Discover(p => p.Type == CardType.SPELL && p[GameTag.SPELL_SCHOOL] == Shadow)
			});
		}

		/// <summary>Justicar's upgrades of the basic Hero Powers, plus Demon Hunter and Death Knight.</summary>
		internal static string UpgradedHeroPower(string id)
		{
			switch (id)
			{
				case "CS1h_001": return "AT_132_PRIEST";
				case "CS2_017": return "AT_132_DRUID";
				case "CS2_034": return "AT_132_MAGE";
				case "CS2_049": return "AT_132_SHAMAN";
				case "CS2_056": return "AT_132_WARLOCK";
				case "CS2_083b": return "AT_132_ROGUE";
				case "CS2_101": return "AT_132_PALADIN";
				case "CS2_102": return "AT_132_WARRIOR";
				case "DS1h_292": return "AT_132_HUNTER";
				case "HERO_10bp": return "HERO_10bp2";
				case "HERO_11bp": return "HERO_11bp2";
				default: return null;
			}
		}

		/// <summary>PlayCard hook right after the card left the hand: Vision of Darkness returns a copy to its place.</summary>
		internal static void AfterHandRemoval(Controller c, IPlayable source, int handPosition)
		{
			if (source.Card.Id != "RLK_816t3" || c.HandZone.IsFull)
				return;
			IPlayable copy = Entity.FromCard(c, source.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
			c.HandZone.Add(copy, Math.Min(handPosition, c.HandZone.Count));
		}

		/// <summary>Game.DeathProcessingAndAuraUpdate hook: Genn becomes the Worgen King when the rest of the hand agrees.</summary>
		internal static void AfterDeathPhase(Game g)
		{
			foreach (Controller c in new[] { g.Player1, g.Player2 })
			{
				if (c?.HandZone == null)
					continue;
				foreach (IPlayable genn in c.HandZone.Where(p => p.Card.Id == "CATA_615").ToArray())
				{
					IPlayable[] rest = c.HandZone.Where(p => p != genn).ToArray();
					if (rest.All(p => p.Cost % 2 == 0) || rest.All(p => p.Cost % 2 != 0))
						Generic.UpgradeInHand(genn, Cards.FromId("CATA_615t"));
				}
			}
		}

		// ------------------------------------------------------------------
		// Dark Gifts, forced end of turn, three Battlecry choices
		// ------------------------------------------------------------------

		/// <summary>Wallow, the Wretched: a copy of every Dark Gift given to a friendly minion (EmeraldDreamMechanics.ApplyDarkGift).</summary>
		internal static void OnDarkGift(Game g, Controller c, IPlayable creator, IPlayable card, string giftEnchantment)
		{
			if (card.Card.Type != CardType.MINION || card.Controller != c)
				return;
			foreach (IPlayable wallow in c.HandZone.Concat(c.DeckZone).Where(p => p != card && p.Card.Id == "EDR_487").ToArray())
			{
				Generic.AddEnchantmentBlock(g, Cards.FromId(giftEnchantment), creator, wallow);
				wallow[GameTag.HAS_DARK_GIFT] = 1;
			}
		}

		/// <summary>End-of-turn tasks of a minion: its own trigger and those of its enchantments.</summary>
		private static IEnumerable<ISimpleTask> EndOfTurnTasks(Minion m)
		{
			IEnumerable<Trigger> Of(Trigger trigger)
			{
				if (trigger is MultiTrigger multi)
					return multi;
				return trigger == null ? Enumerable.Empty<Trigger>() : new[] { trigger };
			}
			if (m.IsSilenced)
				yield break;
			foreach (Trigger trigger in Of(m.Card.Power?.Trigger))
				if (trigger.Type == TriggerType.TURN_END && trigger.SingleTask != null)
					yield return trigger.SingleTask;
		}

		private static void AddOthers(IDictionary<string, CardDef> cards)
		{
			// [EDR_487] Wallow, the Wretched - While this is in your hand or deck, it gains a copy of every Dark Gift
			// given to your minions (OnDarkGift).
			cards["EDR_487"] = new CardDef();

			// [EDR_654] Overgrown Horror - Taunt. Battlecry: Reduce the Cost of minions in your hand with Dark Gifts by (2).
			cards["EDR_654"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					foreach (IPlayable p in c.HandZone.Where(p => p.Card.Type == CardType.MINION && p[GameTag.HAS_DARK_GIFT] > 0).ToArray())
						Effects.ReduceCost(2).ApplyTo(p);
				})
			});

			// [CATA_472] Inspiring Maul - Deathrattle: Trigger a random friendly minion's end of turn effect.
			cards["CATA_472"] = new CardDef(new Power
			{
				DeathrattleTask = new CustomTask((g, c, s, t, st) =>
				{
					Minion[] owners = c.BoardZone.GetAll()
						.Where(m => !m.ToBeDestroyed && m.Health > 0 && EndOfTurnTasks(m).Any()).ToArray();
					if (owners.Length == 0)
						return;
					g.OnRandomHappened(owners.Length > 1);
					Minion picked = owners[g.Random.Next(owners.Length)];
					foreach (ISimpleTask task in EndOfTurnTasks(picked))
						g.TaskQueue.Enqueue(task, c, picked, null);
				})
			});

			// [CATA_699] Dread Leviathan - Taunt. Battlecry: Choose an enemy minion to steal 3 Health from, three times.
			// Replay: the first choice is the Battlecry target, CATA_699e takes 3 Health, CATA_699e2 gives 3 Health;
			// the second and third choices are made after it.
			cards["CATA_699"] = new CardDef(EnemyMinionIfAvailable, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (!(t is Minion first) || !(s is Minion leviathan))
						return;
					Steal(g, leviathan, first);
					ChooseSteal(c, leviathan, 2);
				})
			});
			cards["CATA_699e"] = new CardDef(new Power { Enchant = new Enchant(Effects.Health_N(-3)) });
			cards["CATA_699e2"] = new CardDef(new Power { Enchant = new Enchant(Effects.Health_N(3)) });
		}

		private static void Steal(Game g, Minion leviathan, Minion victim)
		{
			Generic.AddEnchantmentBlock(g, Cards.FromId("CATA_699e"), leviathan, victim);
			if (leviathan.Zone == leviathan.Controller.BoardZone)
				Generic.AddEnchantmentBlock(g, Cards.FromId("CATA_699e2"), leviathan, leviathan);
		}

		private static void ChooseSteal(Controller c, Minion leviathan, int left)
		{
			if (left <= 0)
				return;
			IEnumerable<IPlayable> victims = c.Opponent.BoardZone.GetAll()
				.Where(m => !m.ToBeDestroyed && m.Health > 0);
			M71.ChooseEntities(c, leviathan, victims, new CustomTask((g, c2, s, t, st) =>
			{
				if (!(s is Minion thief))
					return;
				if (t is Minion victim)
					Steal(g, thief, victim);
				ChooseSteal(c2, thief, left - 1);
			}));
		}

		// ------------------------------------------------------------------
		// Titans: Argus (side aura) and The Primus (Discover after an ability)
		// ------------------------------------------------------------------

		internal static string[] AbilityIds(string id) =>
			id == "TTN_862" ? new[] { "TTN_862t1", "TTN_862t2", "TTN_862t3" } :
			// Replay: SubOption 0 is Runes of Blood, SubOption 2 Runes of the Unholy.
			id == "TTN_737" ? new[] { "TTN_737t", "TTN_737t3", "TTN_737t1" } : null;

		internal static bool IsTargeted(string id, int ability) => id == "TTN_737" && ability == 1;

		internal static bool ValidTarget(Minion source, int ability, ICharacter target)
		{
			if (!IsTargeted(source.Card.Id, ability))
				return target == null;
			return target is Minion m && m.Game == source.Game && m.Controller != source.Controller &&
				m.Zone == m.Controller.BoardZone && !m.Untouchable && !m.IsDead && !m.HasStealth && !m.IsImmune;
		}

		private static void AddTitans(IDictionary<string, CardDef> cards)
		{
			// [TTN_862] Argus, the Emerald Star - Titan. Minions to the left of this have Rush, and ones to the right
			// have Lifesteal. Replay: the Elementals of Argunite Army got Rush or Lifesteal by their side.
			cards["TTN_862"] = new CardDef(new Power
			{
				Aura = new SideAura(new IEffect[] { Effects.Rush }, new IEffect[] { Effects.Lifesteal })
			});
			cards["TTN_862t1e"] = new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(3)) });
			cards["TTN_862t3e"] = new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(2)) });

			// [TTN_737] The Primus - Titan. After this uses an ability, Discover a card with that Rune.
			cards["TTN_737"] = new CardDef();
			cards["TTN_737t2"] = new CardDef();
			cards["TTN_737te"] = new CardDef(new Power { Enchant = new Enchant(Effects.Health_N(0)) { UseScriptTag = true } });
			// Runes of Frost: the next spell costs (3) less and has Spell Damage +3; both end when a spell is cast.
			cards["TTN_737e"] = new CardDef(new Power
			{
				Aura = new MultiAura(
					new Aura(AuraType.CONTROLLER, new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 3)),
					new Aura(AuraType.HAND, Effects.ReduceCost(3)) { Condition = Conditions.SelfCondition.IsSpell }),
				Trigger = new Trigger(TriggerType.AFTER_CAST)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = RemoveEnchantmentTask.Task
				}
			});

			foreach (string root in new[] { "TTN_862", "TTN_737" })
				foreach (string ability in AbilityIds(root))
					cards[ability] = new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_LITERALLY_UNPLAYABLE, 0 } });
		}

		internal static bool Use(Minion source, int ability, ICharacter target)
		{
			Controller c = source.Controller;
			Game g = source.Game;
			switch (source.Card.Id)
			{
				case "TTN_862":
					if (ability == 1)
						P63.Discover(p => p.Type == CardType.MINION && p.Deathrattle, afterPick: new CustomTask((g2, c2, s2, t2, st2) =>
						{
							if (t2 is IPlayable picked && picked.Zone is HandZone)
								Generic.AddEnchantmentBlock(g2, Cards.FromId("TTN_862t1e"), (IPlayable)s2, picked);
						})).Process(g, c, source, null);
					else if (ability == 2)
						foreach (IPlayable p in c.HandZone.Where(p => p.Card.Type == CardType.MINION).ToArray())
							Generic.AddEnchantmentBlock(g, Cards.FromId("TTN_862t3e"), source, p);
					else
						SummonAroundRightFirst(source, "TTN_862t4", 4);
					return true;
				case "TTN_737":
					if (ability == 1 && target is Minion victim)
					{
						int health = victim.Health;
						victim.Destroy();
						Generic.AddEnchantmentBlock(g, Cards.FromId("TTN_737te"), source, source, health);
						Generic.AddEnchantmentBlock(g, Cards.FromId("TTN_737te"), source, c.Hero, health);
					}
					else if (ability == 2)
						Generic.AddEnchantmentBlock(g, Cards.FromId("TTN_737e"), source, c);
					else if (ability == 3)
						for (int i = 0; i < 2; i++)
							M71.Summon(c, "TTN_737t2", source);
					// Replay: the Discover is a trigger after the ability's deaths.
					g.ProcessTasks();
					g.DeathProcessingAndAuraUpdate();
					GameTag rune = ability == 1 ? GameTag.COST_BLOOD : ability == 2 ? GameTag.COST_FROST : GameTag.COST_UNHOLY;
					P63.Discover(p => p[rune] > 0).Process(g, c, source, null);
					return true;
				default:
					return false;
			}
		}

		/// <summary>Replay (Argunite Army): the first token stands right of the source, then left, then right…</summary>
		private static void SummonAroundRightFirst(Minion source, string id, int count)
		{
			Controller c = source.Controller;
			int right = 0, left = 0;
			for (int i = 0; i < count && !c.BoardZone.IsFull; i++)
			{
				int pos;
				if (source.Zone != c.BoardZone)
					pos = -1;
				else if (i % 2 == 0)
					pos = source.ZonePosition + 1 + right++;
				else
				{
					pos = source.ZonePosition;
					left++;
				}
				M71.Summon(c, id, source, pos);
			}
		}

		// ------------------------------------------------------------------
		// Standard Pack
		// ------------------------------------------------------------------

		/// <summary>
		/// Cards of a Standard pack: collectible Standard cards outside the Core set (the replays show only expansion
		/// cards), by rarity. Rarity per card follows the published pack odds (see the card set report).
		/// </summary>
		private static Dictionary<Rarity, Card[]> _packPool;

		internal static Dictionary<Rarity, Card[]> PackPool()
		{
			if (_packPool != null)
				return _packPool;
			// Expansion packs exclude Core and include collectible heroes and Titans.
			var expansions = new[] { CardSet.EMERALD_DREAM, CardSet.THE_LOST_CITY, CardSet.TIME_TRAVEL,
				CardSet.CATACLYSM, CardSet.ESCAPEFROM_VIOLET_HOLD, CardSet.BE };
			Card[] all = Cards.All.Where(p => p.Collectible && expansions.Contains(p.Set) && Cards.CanGenerate(p) &&
				p.Rarity != Rarity.FREE && p.Type != CardType.HERO_POWER).ToArray();
			_packPool = new Dictionary<Rarity, Card[]>
			{
				[Rarity.COMMON] = all.Where(p => p.Rarity == Rarity.COMMON).ToArray(),
				[Rarity.RARE] = all.Where(p => p.Rarity == Rarity.RARE).ToArray(),
				[Rarity.EPIC] = all.Where(p => p.Rarity == Rarity.EPIC).ToArray(),
				[Rarity.LEGENDARY] = all.Where(p => p.Rarity == Rarity.LEGENDARY).ToArray(),
			};
			return _packPool;
		}

		// Per mille: legendary 11, epic 44, rare 229, common 716 (community-measured pack odds).
		private static Rarity RollRarity(Game g, bool atLeastRare)
		{
			int roll = g.Random.Next(1000);
			if (roll < 11) return Rarity.LEGENDARY;
			if (roll < 55) return Rarity.EPIC;
			if (roll < 284 || atLeastRare) return Rarity.RARE;
			return Rarity.COMMON;
		}

		internal static Card[] OpenPack(Game g)
		{
			Dictionary<Rarity, Card[]> pool = PackPool();
			var pack = new Card[5];
			bool rare = false;
			for (int i = 0; i < 5; i++)
			{
				Rarity rarity = RollRarity(g, i == 4 && !rare);
				rare |= rarity != Rarity.COMMON;
				Card[] cards = pool[rarity];
				pack[i] = cards[g.Random.Next(cards.Length)];
			}
			g.OnRandomHappened(true);
			return pack;
		}

		private static void PlayFromPack(Game g, Controller c, IEntity source, Card card)
		{
			IPlayable entity = Entity.FromCard(c, card, new EntityData
			{
				[GameTag.CREATOR] = source.Id, [GameTag.DISPLAYED_CREATOR] = source.Id
			});
			switch (entity)
			{
				case Minion minion:
					if (c.BoardZone.IsFull)
						return;
					Generic.SummonBlock.Invoke(g, minion, -1, source);
					break;
				case Weapon weapon:
					weapon.Card.Power?.Aura?.Activate(weapon);
					weapon.Card.Power?.Trigger?.Activate(weapon);
					c.Hero.AddWeapon(weapon);
					break;
				case Spell spell:
					if (spell.IsSecret && !c.SecretZone.CanAdd(spell))
						return;
					ICharacter target = spell.GetRandomValidTarget();
					if (card.MustHaveTargetToPlay && target == null)
						return;
					Generic.CastSpell.Invoke(c, g, spell, target, card.ChooseOne ? g.Random.Next(1, 3) : -1);
					break;
				case Hero hero:
					Generic.PlayHero.Invoke(c, g, hero, null, card.ChooseOne ? g.Random.Next(1, 3) : -1);
					break;
				default:
					return;
			}
			g.DeathProcessingAndAuraUpdate();
			while (c.Choice != null)
			{
				Generic.ChoicePick.Invoke(c, g, c.Choice.Choices.Choose(g.Random));
				g.DeathProcessingAndAuraUpdate();
			}
		}

		private static void AddStandardPack(IDictionary<string, CardDef> cards)
		{
			// [CORE_WON_145] Avatar of Hearthstone - Battlecry: Open a Standard Pack. Play all cards from it.
			// Replay: five pack cards are created, then a copy of each is played in pack order: minions are summoned
			// (no Battlecry block), spells cast, a Choose One spell resolves one of its options.
			cards["CORE_WON_145"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					foreach (Card card in OpenPack(g))
					{
						if (g.State != State.RUNNING)
							return;
						PlayFromPack(g, c, s, card);
					}
				})
			});
		}
	}
}
