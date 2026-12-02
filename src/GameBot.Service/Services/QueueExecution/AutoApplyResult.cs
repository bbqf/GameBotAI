using System;
using System.Collections.Generic;

namespace GameBot.Service.Services.QueueExecution;

/// <summary>The result of one automatic apply of template changes (feature 217).</summary>
internal enum AutoApplyState {
  /// <summary>The differences are in the run plan.</summary>
  Applied,

  /// <summary>The run and the template had no differences.</summary>
  NothingToApply,

  /// <summary>The template or the run has entries with no ID. The operator upgrades the template first.</summary>
  NeedsUpgrade,

  /// <summary>A check failed. The queue is unchanged.</summary>
  Failed
}

/// <summary>Who started an automatic apply. Used for the log only.</summary>
internal enum AutoApplyCaller {
  /// <summary>The run loop, at the gate between two firing groups.</summary>
  RunLoopGate,

  /// <summary>The auto-apply service, while the operator pause holds the run.</summary>
  OperatorPaused,

  /// <summary>The auto-apply service, while a failure-policy pause holds the run.</summary>
  PolicyPaused
}

/// <summary>The record of the last automatic apply of a run.</summary>
internal sealed record AutoApplyResult(DateTimeOffset At, AutoApplyState State, int AppliedCount, IReadOnlyList<string> Errors);
