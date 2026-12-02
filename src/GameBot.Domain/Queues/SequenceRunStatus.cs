namespace GameBot.Domain.Queues;

/// <summary>
/// The status of one completed sequence run that a queue started (feature 105). The store and the API
/// write the value as camel-case text: <c>success</c>, <c>failure</c>, <c>cancelled</c> or <c>goalReached</c>.
/// </summary>
public enum SequenceRunStatus {
  /// <summary>The run completed without a failure. A run that a Break step ends is a success.</summary>
  Success,

  /// <summary>The run ended with an error or a failed step.</summary>
  Failure,

  /// <summary>
  /// The queue stopped the run: a stop by hand, a failure-policy stop, or the sequence time limit
  /// (watchdog).
  /// </summary>
  Cancelled,

  /// <summary>A goal-reached step ended the run. It is not a success and not a failure.</summary>
  GoalReached
}
