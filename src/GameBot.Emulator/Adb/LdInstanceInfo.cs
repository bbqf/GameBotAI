namespace GameBot.Emulator.Adb;

/// <summary>One LDPlayer instance from <c>ldconsole list2</c> (feature 230).</summary>
/// <param name="Index">The instance index. The ADB serial is <see cref="LdInstanceMapper.SerialForIndex"/> of it.</param>
/// <param name="Name">The name of the instance in LDPlayer.</param>
/// <param name="IsRunning">True when Android in the instance has started.</param>
public sealed record LdInstanceInfo(int Index, string Name, bool IsRunning) {
  /// <summary>
  /// True when <c>list2</c> shows a player process or a VM process for the instance (feature 234). After
  /// <c>ldconsole quit</c>, <c>isrunning</c> gives "stop" before the VM process ends. The VM process holds the disk files
  /// until it ends, so a <c>remove</c> or a write of the configuration must wait for it.
  /// </summary>
  public bool HasProcess { get; init; }
}
