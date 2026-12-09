global using System.Numerics;

namespace ECommons.Configuration;

// The production configuration only needs this obsolete marker interface;
// tests intentionally do not initialize Dalamud or load the game process.
public interface IEzConfig;
