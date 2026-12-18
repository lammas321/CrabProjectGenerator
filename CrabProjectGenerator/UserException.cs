using System;

namespace CrabProjectGenerator;

/// <summary>A problem the person running the tool can fix, shown without a stack trace.</summary>
public sealed class UserException(string message) : Exception(message);