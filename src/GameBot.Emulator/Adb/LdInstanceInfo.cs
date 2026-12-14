namespace GameBot.Emulator.Adb;

/// <summary>One LDPlayer instance from <c>ldconsole list2</c> (feature 230).</summary>
/// <param name="Index">The instance index. The ADB serial is <see cref="LdInstanceMapper.SerialForIndex"/> of it.</param>
/// <param name="Name">The name of the instance in LDPlayer.</param>
/// <param name="IsRunning">True when Android in the instance has started.</param>
public sealed record LdInstanceInfo(int Index, string Name, bool IsRunning);
