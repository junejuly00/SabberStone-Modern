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
using SabberStoneCore.Model.Zones;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using M63 = SabberStoneCore.CardSets.Standard.GoldwingMinionsCardsGen;
using M74 = SabberStoneCore.CardSets.Standard.StrangeEnergyMinionsCardsGen;

namespace SabberStoneCore.CardSets.Standard
{
	internal static class FestivalACardsGen
	{
		private const int Holy = 5;

		private static readonly Dictionary<PlayReq, int> MinionTarget = new Dictionary<PlayReq, int>
		{
			{ PlayReq.REQ_TARGET_IF_AVAILABLE, 0 },
			{ PlayReq.REQ_MINION_TARGET, 0 }
		};

		private static Trigger ChangeOnTurnEnd(string otherId) => new Trigger(TriggerType.TURN_END)
		{
			EitherTurn = true,
			TriggerActivation = TriggerActivation.HAND,
			SingleTask = new ChangeEntityTask(otherId)
		};

		internal static bool FanGrantsStealth(Character target) => target.AppliedEnchantments?.Any(e =>
			e.Card.Id == "ETC_108e" && e[GameTag.TAG_SCRIPT_DATA_NUM_2] == 0 &&
			e.OngoingEffect is FanLinkAura aura && aura.Applies) == true;

		internal static void BreakFanStealth(Character target)
		{
			if (target.AppliedEnchantments == null)
				return;
			foreach (Enchantment link in target.AppliedEnchantments)
				if (link.Card.Id == "ETC_108e")
					link[GameTag.TAG_SCRIPT_DATA_NUM_2] = 1;
		}

		private static ISimpleTask BindFan(string id) => new CustomTask((g, c, s, t, st) =>
		{
			if (s is Minion && t is Minion)
				M74.Enchant(g, s, t, id, s.Card.AssetId);
		});

		private static Minion[] ActiveMinions(Controller controller) =>
			M74.Row(controller).Where(minion => !minion.Untouchable).ToArray();

		private static ISimpleTask Pop(int damage, int bonus) => ComplexTask.Create(
			new DamageTask(damage, EntityType.ALLMINIONS, true),
			new CustomTask((game, controller, source, target, stack) =>
			{
				if (controller.BoardZone.IsFull)
					return;

				var popstar = Entity.FromCard(controller, Cards.FromId("ETC_314t2"), new EntityData
				{
					{ GameTag.ZONE, (int)Zone.PLAY },
					{ GameTag.DISPLAYED_CREATOR, source.Id }
				}) as Minion;
				if (popstar == null)
					return;

				Effects.Attack_N(bonus).ApplyTo(popstar);
				Effects.Health_N(bonus).ApplyTo(popstar);
				Generic.SummonBlock.Invoke(game, popstar, -1, source);
			}));

		private static ISimpleTask DreamboatBattlecry => new CustomTask((game, controller, source, target, stack) =>
		{
			if (!(source is Minion dreamboat))
				return;

			int overhealed = 0;
			Minion[] recipients = ActiveMinions(controller).Where(minion => minion != dreamboat).ToArray();
			foreach (Minion recipient in recipients)
				if (recipient.HealAndGetOverheal(dreamboat, 3) > 0)
					overhealed++;

			for (int i = 0; i < overhealed; i++)
				Generic.AddEnchantmentBlock(game, Cards.FromId("ETC_332e"), dreamboat, dreamboat);
		});

		internal static void AddAll(IDictionary<string, CardDef> cards)
		{
			cards["ETC_107"] = new CardDef(MinionTarget,
				new Power { PowerTask = BindFan("ETC_107e") });
			cards["ETC_107e"] = new CardDef(new Power
			{
				Aura = new FanLinkAura(Effects.Attack_N(4))
			});

			cards["ETC_108"] = new CardDef(MinionTarget,
				new Power { PowerTask = BindFan("ETC_108e") });
			cards["ETC_108e"] = new CardDef(new Power
			{
				Aura = new FanLinkAura()
			});

			cards["ETC_111"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.TURN_END)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((game, controller, source, target, stack) =>
					{
						if (controller.Opponent.DeckZone.IsFull)
							return;

						Card spell = M63.RandomCard(game, card => card.Type == CardType.SPELL);
						if (spell == null)
							return;

						IPlayable entity = Entity.FromCard(controller.Opponent, spell, new EntityData
						{
							{ GameTag.DISPLAYED_CREATOR, source.Id }
						});
						controller.Opponent.DeckZone.Add(entity);
					})
				}
			});

			cards["ETC_200"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((game, controller, source, target, stack) =>
				{
					for (int i = 0; i < 2; i++)
					{
						IPlayable drawn = M74.DrawWhere(game, controller,
							card => card.Card.Type == CardType.MINION && card.Card[GameTag.RUSH] > 0);
						if (drawn != null && drawn.Zone == controller.HandZone)
							Generic.AddEnchantmentBlock(game, Cards.FromId("ETC_200e"),
								(IPlayable)source, drawn);
					}
				})
			});
			cards["ETC_200e"] = new CardDef(new Power
			{
				Enchant = new Enchant(Effects.ReduceCost(1))
			});

			cards["ETC_314"] = new CardDef(new Power
			{
				PowerTask = Pop(3, 5),
				Trigger = ChangeOnTurnEnd("ETC_314t")
			});
			cards["ETC_314t"] = new CardDef(new Power
			{
				PowerTask = Pop(6, 2),
				Trigger = ChangeOnTurnEnd("ETC_314")
			});

			cards["ETC_328"] = new CardDef(new Power
			{
				DeathrattleTask = new CustomTask((game, controller, source, target, stack) =>
				{
					if (controller.BoardZone.IsFull || !(source is Minion dancer))
						return;

					Minion pick = M74.RandomOf(game, controller.DeckZone.OfType<Minion>()
						.Where(minion => minion.Card.Type == CardType.MINION && minion.AttackDamage < dancer.AttackDamage)
						.ToList());
					if (pick != null)
						Generic.SummonBlock.Invoke(game, (Minion)controller.DeckZone.Remove(pick), -1, source);
				})
			});

			cards["ETC_330"] = new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(
					new SetGameTagTask(GameTag.DIVINE_SHIELD, 1, EntityType.HERO),
					new AddEnchantmentTask("ETC_330e1", EntityType.CONTROLLER))
			});
			cards["ETC_330e1"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.SPELL_CAST_RESOLVED)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					Condition = new SelfCondition(playable => playable is Spell spell &&
						spell.Card[GameTag.SPELL_SCHOOL] == Holy),
					SingleTask = new SetGameTagTask(GameTag.DIVINE_SHIELD, 1, EntityType.HERO)
				}
			});

			cards["ETC_332"] = new CardDef(new Power { PowerTask = DreamboatBattlecry });

			cards["ETC_336"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((game, controller, source, target, stack) =>
				{
					if (!(source is Minion freebird))
						return;

				int copies = Math.Max(0, controller.PlayHistory.Count(entry => entry.SourceId > 0 &&
					entry.SourceCard?.Id == "ETC_336") - 1);
					for (int i = 0; i < copies; i++)
						Generic.AddEnchantmentBlock(game, Cards.FromId("ETC_336e"), freebird, freebird);
				})
			});

			cards["ETC_358"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((game, controller, source, target, stack) =>
				{
					if (ActiveMinions(controller).Any(minion => minion != source))
						return;
					M63.AddToHand(controller, source, Cards.FromId("ETC_358"));
				})
			});

			cards["ETC_370"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((game, controller, source, target, stack) =>
				{
					foreach (int cost in new[] { 6, 5, 4, 3 })
					{
						if (controller.BoardZone.IsFull)
							break;
						M63.Summon(game, controller, source, M63.RandomCard(game,
							card => card.Type == CardType.MINION && card.Cost == cost));
					}
				})
			});

			cards["ETC_379"] = new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(
					new AddEnchantmentTask("ETC_379e", EntityType.HERO),
					new ArmorTask(4)),
				Trigger = ChangeOnTurnEnd("ETC_379t")
			});
			cards["ETC_379e"] = new CardDef(new Power
			{
				Enchant = new Enchant(Effects.Attack_N(2)) { IsOneTurnEffect = true }
			});
			cards["ETC_379t"] = new CardDef(new Power
			{
				PowerTask = ComplexTask.Create(
					new AddEnchantmentTask("ETC_379e2", EntityType.HERO),
					new ArmorTask(2)),
				Trigger = ChangeOnTurnEnd("ETC_379")
			});
			cards["ETC_379e2"] = new CardDef(new Power
			{
				Enchant = new Enchant(Effects.Attack_N(4)) { IsOneTurnEffect = true }
			});

			cards["ETC_399"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.AFTER_ATTACK)
				{
					TriggerSource = TriggerSource.FRIENDLY,
					SingleTask = new CustomTask((game, controller, source, target, stack) =>
					{
						if (!(target is Minion attacker) || !attacker.IsRush)
							return;

						foreach (Minion minion in ActiveMinions(controller))
							Generic.AddEnchantmentBlock(game, Cards.FromId("ETC_399e"), (IPlayable)source, minion);
					})
				}
			});
			cards["ETC_399e"] = new CardDef(new Power
			{
				Enchant = new Enchant(Effects.Attack_N(1))
			});

			cards["ETC_400"] = new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.DEATH)
				{
					TriggerSource = TriggerSource.WEAPON,
					OwnerCondition = (owner, sender) => sender is Weapon weapon &&
						owner.Controller == weapon.Controller && owner.Controller.Hero.Weapon == weapon,
					SingleTask = new CustomTask((game, controller, source, target, stack) =>
					{
						// The equip below replaces the current weapon, which is another "destroyed" event.
						// Only fill an empty slot, otherwise the trigger re-arms itself forever
						if (controller.Hero.Weapon != null)
							return;
						Card weapon = M63.RandomCard(game, card => card.Type == CardType.WEAPON &&
							Cards.IsClassCard(card, CardClass.DEMONHUNTER));
						if (weapon != null)
							new WeaponTask(weapon.Id).Process(game, controller, source, target, stack);
					})
				}
			});

			cards["ETC_408"] = new CardDef(new Power
			{
				PowerTask = new CustomTask((game, controller, source, target, stack) =>
				{
					if (!(source is Minion slider))
						return;

					int types = BonusMechanics.DifferentRacesPlayed(controller, slider);
					for (int i = 0; i < types; i++)
						Generic.AddEnchantmentBlock(game, Cards.FromId("ETC_408e"), slider, slider);
				})
			});
			cards["ETC_314t2"] = new CardDef();
			cards["ETC_332e"] = new CardDef(new Power
			{
				Enchant = new Enchant(Effects.AttackHealth_N(1))
			});
			cards["ETC_336e"] = new CardDef(new Power
			{
				Enchant = new Enchant(Effects.AttackHealth_N(1))
			});
			cards["ETC_408e"] = new CardDef(new Power
			{
				Enchant = new Enchant(Effects.AttackHealth_N(1))
			});
		}

		private sealed class FanLinkAura : IAura
		{
			private readonly IEffect _effect;
			private Enchantment _link;
			private bool _applied;

			internal FanLinkAura(IEffect effect = null)
			{
				_effect = effect;
			}

			public IPlayable Owner => _link;
			internal bool Applies => _applied;

			public void Activate(IPlayable owner) => Attach(owner, false).Update();
			public void Clone(IPlayable clone) => Attach(clone, _applied);

			private FanLinkAura Attach(IPlayable owner, bool applied)
			{
				var aura = new FanLinkAura(_effect) { _link = (Enchantment)owner, _applied = applied };
				owner.OngoingEffect = aura;
				owner.Game.Auras.Add(aura);
				return aura;
			}

			public void Update()
			{
				// Remornia (REV_316) carries her enchantments over when she becomes a weapon: the link ends there.
				if (!(_link.Creator is Minion creator) || !(_link.Target is Minion target))
				{
					_link.Remove();
					return;
				}
				if (creator.IsSilenced || creator.Card.AssetId != _link.ScriptTag1 ||
					(creator.Zone != null && creator.Zone != creator.Controller.BoardZone) ||
					(target.Zone != null && target.Zone != target.Controller.BoardZone))
				{
					_link.Remove();
					return;
				}

				bool applies = creator.Zone == creator.Controller.BoardZone && !creator.IsDead && !creator.Untouchable &&
					target.Zone == target.Controller.BoardZone && !target.Untouchable;
				if (applies == _applied)
					return;
				if (applies)
					_effect?.ApplyAuraTo(target);
				else
					_effect?.RemoveAuraFrom(target);
				_applied = applies;
			}

			public void Remove()
			{
				if (_applied && _link.Target is Minion target)
					_effect?.RemoveAuraFrom(target);
				_applied = false;
				_link.OngoingEffect = null;
				_link.Game.Auras.Remove(this);
			}
		}
	}
}
