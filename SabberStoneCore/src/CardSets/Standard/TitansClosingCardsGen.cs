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
using BoardEffects = SabberStoneCore.CardSets.Standard.StrangeEnergyMinionsCardsGen;
using Pools = SabberStoneCore.CardSets.Standard.GoldwingMinionsCardsGen;

namespace SabberStoneCore.CardSets.Standard
{
	internal static class TitansClosingCardsGen
	{
		private const GameTag HodirMinions = (GameTag)92704;
		private const GameTag JotunActive = (GameTag)92705;
		internal const GameTag LastSpellDrawTurn = (GameTag)92706;
		private const GameTag KthirDisguise = (GameTag)92708;
		private const GameTag KrakenPrey = (GameTag)92709;

		internal static void OnTurnStart(Game game, Controller controller)
		{
			if (controller.Opponent.DeckZone.IsEmpty)
				return;
			foreach (IPlayable card in controller.HandZone.ToArray())
			{
				if (card.Card.Id != "TTN_741" && card[KthirDisguise] == 0)
					continue;
				IPlayable other = BoardEffects.RandomOf(game, controller.Opponent.DeckZone.ToArray());
				IPlayable changed = Generic.ChangeEntityBlock(controller, card, other.Card, true);
				changed[KthirDisguise] = 1;
			}
		}

		internal static void OnMinionPlayed(Controller controller, Minion minion)
		{
			if (controller[HodirMinions] == 0)
				return;
			if (--controller[HodirMinions] == 0)
				controller.NativeTags.Remove(HodirMinions);
			BoardEffects.Enchant(controller.Game, minion, minion, "TTN_752e1");
		}

		internal static bool RecordSpellDraw(Controller controller, IPlayable drawn)
		{
			int turn = controller.Game.Turn;
			if (!(drawn is Spell) || turn <= 0 || controller[LastSpellDrawTurn] == turn)
				return false;
			controller[LastSpellDrawTurn] = turn;
			return controller[JotunActive] != 0;
		}

		internal static void CopyDrawnSpell(Game game, Controller controller, IPlayable drawn)
		{
			if (!(drawn is Spell original) || controller.Hero.ToBeDestroyed || controller.Opponent.Hero.ToBeDestroyed)
				return;
			var spell = (Spell)Generic.Copy(controller, original, original, Zone.PLAY, summon: false, copyNativeTags: true);
			spell.OngoingEffect?.Remove();
			IPlayable targeting = spell;
			int option = 0;
			if (!controller.ChooseBoth && spell.ChooseOnePlayables?.Length > 0)
			{
				var options = spell.ChooseOnePlayables;
				game.OnRandomHappened(options.Length > 1);
				option = game.Random.Next(options.Length) + 1;
				targeting = options[option - 1];
			}
			ICharacter[] valid = targeting.ValidPlayTargets.ToArray();
			ICharacter[] enemies = valid.Where(target => target.Controller == controller.Opponent).ToArray();
			ICharacter target = BoardEffects.RandomOf(game, enemies.Length > 0 ? enemies : valid);
			if (target == null && targeting.Card.MustHaveTargetToPlay)
			{
				controller.GraveyardZone.Add(spell);
				return;
			}

			var previousEvent = game.CurrentEventData;
			var previousChoice = controller.Choice;
			controller.Choice = null;
			try
			{
				spell.CardTarget = target?.Id ?? 0;
				game.CurrentEventData = new EventMetaData(spell, target);
				Generic.CastSpell(controller, game, spell, target, option);
				game.DeathProcessingAndAuraUpdate();
				ReplayCardsGen.ResolveReplayChoices(game, controller);
			}
			finally
			{
				game.CurrentEventData = previousEvent;
				controller.Choice = previousChoice;
			}
		}

		internal static void AddAll(IDictionary<string, CardDef> cards)
		{
			cards["TTN_731"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.DRAW)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					Condition = new SelfCondition(p => p.Controller.NumCardsDrawnThisTurn == 2),
					SingleTask = new DestroyTask(EntityType.SOURCE)
				}
			});
			cards["TTN_741"] = new CardDef();
			cards["TTN_752"] = Effect(new CustomTask((g, c, s, t, st) => c[HodirMinions] += 3));
			cards["TTN_752e1"] = new CardDef(new Power { Enchant = new Enchant(Effects.SetAttackHealth(8)) });
			cards["TTN_754"] = new CardDef(new Dictionary<PlayReq, int>
			{
				{ PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 },
				{ PlayReq.REQ_FRIENDLY_TARGET, 0 }, { PlayReq.REQ_NONSELF_TARGET, 0 }
			}, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) =>
				{
					if (t is Minion prey && prey.Zone == c.BoardZone && !prey.ToBeDestroyed)
					{
						s[KrakenPrey] = prey.Card.AssetId;
						prey.Destroy();
					}
				}),
				DeathrattleTask = new CustomTask((g, c, s, t, st) =>
				{
					int prey = s[KrakenPrey];
					if (prey > 0)
						Pools.Summon(g, c, s, Cards.FromAssetId(prey));
				})
			});
			cards["TTN_832"] = Effect(new DamageTask(4, EntityType.HERO));
			cards["TTN_842"] = Effect(new CustomTask((g, c, s, t, st) => c[JotunActive] = 1));
			cards["TTN_844"] = new CardDef(new Power
			{
				Aura = new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD, p => p.Controller.NumCardsDrawnThisTurn)
			});
			cards["TTN_853"] = new CardDef(new Dictionary<PlayReq, int>
			{
				{ PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
			}, new Power
			{
				PowerTask = ComplexTask.Create(new AddEnchantmentTask("TTN_853e", EntityType.TARGET),
					new DamageTask(1, EntityType.ENEMIES, true))
			});
			cards["TTN_853e"] = new CardDef(new Power { Enchant = new Enchant(Effects.SetMaxHealth(1)) });
			cards["TTN_856"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_END)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new SummonTask("TTN_900t")
				}
			});
			cards["TTN_857"] = Effect(new CustomTask((g, c, s, t, st) =>
			{
				Card[] dead = c.GraveyardZone.OfType<Minion>()
					.Where(m => m.IsDead && m.Card.Type == CardType.MINION && Cards.IsClassCard(m.Card, c.HeroClass))
					.Select(m => m.Card).ToArray();
				for (int attack = 2; attack <= 4 && !c.BoardZone.IsFull; attack++)
					Pools.Summon(g, c, s, BoardEffects.RandomOf(g, dead.Where(card => card.ATK == attack).ToArray()));
			}));
			cards["TTN_859"] = new CardDef(new Power
			{
				DeathrattleTask = new CustomTask((g, c, s, t, st) =>
					Pools.AddToHand(c, s, c.Opponent.PlayHistory.LastOrDefault().SourceCard))
			});
			cards["TTN_926"] = new CardDef(new[] { "TTN_926a", "TTN_926b" }, null);
			cards["TTN_926a"] = Effect(new SummonTask("TTN_950t2", 3));
			cards["TTN_926b"] = Effect(new CustomTask((g, c, s, t, st) =>
			{
				foreach (Minion treant in BoardEffects.Row(c).Where(IsTreant))
					TransformAncient(c, treant);
			}));
			cards["TTN_927"] = new CardDef(BoardEffects.FriendlyMinionIfAvailable, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, st) => TransformAncient(c, t as Minion))
			}) { TargetingPredicate = target => IsTreant(target as Minion) };
		}

		private static CardDef Effect(ISimpleTask task) => new CardDef(new Power { PowerTask = task });

		private static bool IsTreant(Minion minion) =>
			minion != null && !minion.ToBeDestroyed && !minion.Untouchable && minion.Card.Name == "Treant";

		private static void TransformAncient(Controller controller, Minion minion)
		{
			if (IsTreant(minion) && minion.Zone == controller.BoardZone)
				Generic.ChangeEntityBlock(controller, minion, Cards.FromId("TTN_903t4"), true);
		}
	}
}
