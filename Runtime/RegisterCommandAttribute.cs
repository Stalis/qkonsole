// Adapted from stillwwater/command_terminal (MIT License, Copyright (c) 2018 Lucas).
using System;

namespace Stalis.QKonsole
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class RegisterCommandAttribute : Attribute
    {
        public int MinArgCount { get; set; }
        public int MaxArgCount { get; set; } = -1;
        public string Name { get; set; }
        public string Help { get; set; }
        public string Hint { get; set; }

        public RegisterCommandAttribute(string commandName = null)
        {
            Name = commandName;
        }
    }
}
