// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SabberStoneBasicAI.Policy;
using SabberStoneBasicAI.Score;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

namespace SabberStoneBasicAI.Search
{
	public static class DeterministicBeamSearch
	{
		public static SearchResult Search(SearchRequest request)
		{
			if (request == null || request.Game == null)
			{
				return SearchResult.Failure("invalid_request", "Request or Game is null");
			}

			if (request.Game.State != State.RUNNING)
			{
				return SearchResult.Failure("empty_options", "Game is not running");
			}

			int playerId = request.PlayerId != 0 ? request.PlayerId : request.Game.CurrentPlayer?.Id ?? 0;
			Controller controller = request.Game.ControllerById(playerId);
			if (controller == null)
			{
				return SearchResult.Failure("invalid_request", "Controller not found for player " + playerId);
			}

			// Root purity invariant: restore root NextCloneIndex in finally block
			int savedNextCloneIndex = request.Game.NextCloneIndex;
			try
			{
				List<PlayerTask> rootOptions = controller.Options();
				if (rootOptions == null || rootOptions.Count == 0)
				{
					return SearchResult.Failure("empty_options", "No legal options available");
				}

				// Step 14: ChoiceTask uses SabberStone-only selector and requests recalculation
				if (rootOptions.Any(t => t.PlayerTaskType == PlayerTaskType.CHOOSE))
				{
					PlayerTask chooseTask = rootOptions.First(t => t.PlayerTaskType == PlayerTaskType.CHOOSE);
					ActionKey chooseKey = ActionKey.From(chooseTask);
					return new SearchResult
					{
						BestAction = chooseTask,
						BestActionKey = chooseKey,
						BestScore = 0,
						StateScore = 0,
						Penalty = 0,
						EvaluatedNodes = 1,
						TerminationReason = "choice_recalculation",
						ReasonCodes = new[] { "sabberstone_choice_selector" },
						BestPath = new[] { chooseKey }
					};
				}

				SearchLimits limits = request.Limits ?? new SearchLimits();
				int maxActions = limits.MaxActionsPerTurn > 0 ? limits.MaxActionsPerTurn : 10;
				int maxWidth = limits.MaxWidth > 0 ? limits.MaxWidth : 32;
				int maxNodes = limits.MaxNodes > 0 ? limits.MaxNodes : 5000;
				Action<Game, PlayerTask> simulationExecutor = request.SimulationExecutor ?? ((game, task) => game.Process(task));
				Stopwatch stopwatch = limits.MaxDecisionMilliseconds.HasValue ? Stopwatch.StartNew() : null;

				int evaluatedNodes = 0;
				int rolloutIndex = 0;
				string terminationReason = "completed";

				Game rootClone = request.Game.Clone(resetRandomSeed: false, history: request.Game.History);
				PolicyObservation rootObs = PolicyObservationFactory.Create(rootClone, playerId);
				int rootScore = VisibleStateScore.Calculate(rootObs);

				SearchNode rootNode = new SearchNode
				{
					Game = rootClone,
					ActionKey = null,
					ActionPath = new List<ActionKey>(),
					Observation = rootObs,
					StateScore = rootScore,
					CumulativePenalty = 0,
					Error = null,
					IsEndTurn = false,
					IsTerminal = rootClone.State != State.RUNNING
				};
				evaluatedNodes++;

				var completedPaths = new List<SearchNode>();
				var currentLevel = new List<SearchNode> { rootNode };

				for (int step = 0; step < maxActions; step++)
				{
					if (evaluatedNodes >= maxNodes)
					{
						terminationReason = "node_budget";
						break;
					}

					if (stopwatch != null && stopwatch.ElapsedMilliseconds >= limits.MaxDecisionMilliseconds.Value)
					{
						terminationReason = "time_budget";
						break;
					}

					if (currentLevel.Count == 0)
						break;

					var nextLevelCandidates = new List<SearchNode>();

					foreach (var node in currentLevel)
					{
						if (node.IsEndTurn || node.IsTerminal)
						{
							completedPaths.Add(node);
							continue;
						}

						if (evaluatedNodes >= maxNodes)
						{
							terminationReason = "node_budget";
							break;
						}

						if (stopwatch != null && stopwatch.ElapsedMilliseconds >= limits.MaxDecisionMilliseconds.Value)
						{
							terminationReason = "time_budget";
							break;
						}

						Controller nodeController = node.Game.ControllerById(playerId);
						List<PlayerTask> nodeOptions = nodeController?.Options();
						if (nodeOptions == null || nodeOptions.Count == 0)
						{
							node.IsEndTurn = true;
							completedPaths.Add(node);
							continue;
						}

						foreach (var option in nodeOptions)
						{
							if (evaluatedNodes >= maxNodes)
							{
								terminationReason = "node_budget";
								break;
							}

							if (stopwatch != null && stopwatch.ElapsedMilliseconds >= limits.MaxDecisionMilliseconds.Value)
							{
								terminationReason = "time_budget";
								break;
							}

							ActionKey actionKey = ActionKey.From(option);
							var newPath = new List<ActionKey>(node.ActionPath) { actionKey };
							rolloutIndex++;

							Game child = node.Game.Clone(resetRandomSeed: false, history: node.Game.History);
							child.SetRandomSeed(StableSearchSeed.Derive(request.PolicySeed, newPath, rolloutIndex));

							List<PlayerTask> childOptions = child.ControllerById(playerId)?.Options();
							PlayerTask childTask = actionKey.Resolve(childOptions);
							if (childTask == null)
								continue;

			try
			{
				simulationExecutor(child, childTask);
			}
			catch (Exception ex)
			{
				// Simulation is authoritative and fail-closed. A failed clone cannot
				// be treated as an absent candidate without hiding an engine defect.
				return SearchResult.Failure(
					"simulation_error",
					ex.GetType().Name + ": " + ex.Message,
					new[] { "simulation_error" });
			}
							evaluatedNodes++;

							PolicyObservation childObs = PolicyObservationFactory.Create(child, playerId);
							int childStateScore = VisibleStateScore.Calculate(childObs);

			int cumulativePenalty = node.CumulativePenalty;
			var reasons = new List<string>(node.ReasonCodes);
			string nodeError = node.Error;

							// Unused mana penalty on EndTurn
							if (actionKey.Type == PlayerTaskType.END_TURN && childObs.CurrentMana > 0)
							{
								cumulativePenalty += childObs.CurrentMana * 2;
								reasons.Add("remaining_mana_penalty");
							}

							// Candidate evaluator adjustments with exception boundary.
							// ChooseTask is SabberStone-only: it must never be sent to the oracle.
							if (request.CandidateEvaluator != null && actionKey.Type != PlayerTaskType.CHOOSE)
							{
								var pathCtx = new SearchPathContext
								{
									ActionPath = newPath,
									RolloutIndex = rolloutIndex
								};
								try
								{
									CandidateAdjustment adj = request.CandidateEvaluator.Evaluate(node.Observation, actionKey, childObs, pathCtx);
									if (adj != null)
									{
										cumulativePenalty += adj.Value;
						if (adj.ReasonCodes != null)
							reasons.AddRange(adj.ReasonCodes);
						if (!string.IsNullOrEmpty(adj.Error))
						{
							reasons.Add("candidate_evaluator_error");
							nodeError = nodeError ?? adj.Error;
						}
					}
				}
				catch (Exception ex)
				{
					reasons.Add("oracle_evaluation_error");
					nodeError = nodeError ?? ex.GetType().Name + ": " + ex.Message;
				}
							}

							if (childObs.HasHiddenDependency)
							{
								reasons.Add("hidden_dependency_fallback");
							}

							bool isEndTurn = actionKey.Type == PlayerTaskType.END_TURN
							                 || child.State != State.RUNNING
							                 || child.CurrentPlayer?.Id != playerId;
							bool isTerminal = child.State != State.RUNNING;

							var childNode = new SearchNode
							{
								Game = child,
								ActionKey = actionKey,
								ActionPath = newPath,
								Observation = childObs,
								StateScore = childStateScore,
				CumulativePenalty = cumulativePenalty,
				ReasonCodes = reasons,
				Error = nodeError,
								IsEndTurn = isEndTurn,
								IsTerminal = isTerminal
							};

							if (isEndTurn || isTerminal)
							{
								completedPaths.Add(childNode);
							}
							else
							{
								nextLevelCandidates.Add(childNode);
							}
						}

						if (evaluatedNodes >= maxNodes || (stopwatch != null && stopwatch.ElapsedMilliseconds >= limits.MaxDecisionMilliseconds.Value))
						{
							break;
						}
					}

					if (nextLevelCandidates.Count > 0)
					{
						currentLevel = nextLevelCandidates
							.OrderByDescending(n => n.TotalScore)
							.ThenBy(n => n.ActionPath != null && n.ActionPath.Count > 0
								? string.Join("->", n.ActionPath.Select(a => a.ToActionId()))
								: string.Empty, StringComparer.Ordinal)
							.Take(maxWidth)
							.ToList();
					}
					else
					{
						currentLevel.Clear();
					}
				}

				var candidateNodes = completedPaths
					.Concat(currentLevel.Where(n => n.ActionPath.Count > 0))
					.ToList();

				if (candidateNodes.Count == 0)
				{
					ActionKey fallbackKey = ActionKey.From(rootOptions[0]);
					return new SearchResult
					{
						BestAction = rootOptions[0],
						BestActionKey = fallbackKey,
						BestScore = rootScore,
						StateScore = rootScore,
						Penalty = 0,
						EvaluatedNodes = evaluatedNodes,
						TerminationReason = terminationReason,
						ReasonCodes = new string[0],
						BestPath = new[] { fallbackKey }
					};
				}

				SearchNode bestNode = candidateNodes
					.OrderByDescending(n => n.TotalScore)
					.ThenBy(n => n.ActionPath != null && n.ActionPath.Count > 0
						? string.Join("->", n.ActionPath.Select(a => a.ToActionId()))
						: string.Empty, StringComparer.Ordinal)
					.First();

				ActionKey firstKey = bestNode.ActionPath.Count > 0
					? bestNode.ActionPath[0]
					: ActionKey.From(rootOptions[0]);

				PlayerTask resolvedRootAction = firstKey.Resolve(rootOptions);
				if (resolvedRootAction == null)
				{
					return SearchResult.Failure("action_resolution_failed", "First action key did not resolve to a root option");
				}

				return new SearchResult
				{
					BestAction = resolvedRootAction,
					BestActionKey = firstKey,
					BestScore = bestNode.TotalScore,
					StateScore = bestNode.StateScore,
					Penalty = bestNode.CumulativePenalty,
					EvaluatedNodes = evaluatedNodes,
					TerminationReason = terminationReason,
					ReasonCodes = bestNode.ReasonCodes,
					Error = bestNode.Error,
					BestPath = bestNode.ActionPath
				};
			}
			finally
			{
				request.Game.NextCloneIndex = savedNextCloneIndex;
			}
		}
	}
}
