using System.Diagnostics;
using Serilog;

namespace SoundDropper;

/// <summary>
/// Plays audio files by starting one <c>ffplay</c> process per sound. Every sound is its own
/// process, so sounds overlap and starting one never cuts another off. The file is read from disk
/// each time it starts, so replacing the file on disk is all it takes to change what a button plays.
/// </summary>
public sealed class SoundEngine : IDisposable
{
	private const string Player = "ffplay";

	private readonly ILogger _logger;
	private readonly object _gate = new();
	private readonly Dictionary<string, Process> _loops = new(StringComparer.Ordinal);
	private readonly Dictionary<Process, string> _shots = [];

	/// <summary>Where the next sound plays: see <see cref="AudioOutput"/>.</summary>
	public string Output { get; set; } = AudioOutput.Default;

	public SoundEngine(ILogger logger) => _logger = logger.ForContext<SoundEngine>();

	public static bool PlayerInstalled() => FindOnPath(Player) is not null;

	public static string NormalizePath(string path)
	{
		var trimmed = path.Trim();
		if (trimmed.StartsWith('~'))
		{
			trimmed = Path.Combine(
				Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
				trimmed.TrimStart('~').TrimStart('/'));
		}

		return Path.GetFullPath(trimmed);
	}

	/// <summary>Plays the file once, right now. It ends and closes on its own.</summary>
	public void PlayOnce(string path, int volume)
	{
		var process = Start(path, volume, loop: false);
		lock (_gate)
		{
			_shots.Add(process, path);
		}

		process.Exited += (_, _) =>
		{
			lock (_gate)
			{
				_shots.Remove(process);
			}

			process.Dispose();
		};
		process.EnableRaisingEvents = true;
		if (process.HasExited)
		{
			lock (_gate)
			{
				_shots.Remove(process);
			}
		}
	}

	/// <summary>True while at least one play-once copy of this file is still sounding.</summary>
	public bool IsPlaying(string path)
	{
		lock (_gate)
		{
			return _shots.Any(shot => shot.Value == path && !shot.Key.HasExited);
		}
	}

	/// <summary>Starts the loop when it is off and stops it when it is on. Returns true when it is now looping.</summary>
	public bool ToggleLoop(string path, int volume)
	{
		lock (_gate)
		{
			if (_loops.TryGetValue(path, out var running) && !running.HasExited)
			{
				Kill(running);
				_loops.Remove(path);
				return false;
			}

			var process = Start(path, volume, loop: true);
			_loops[path] = process;
			return true;
		}
	}

	public bool IsLooping(string path)
	{
		lock (_gate)
		{
			if (_loops.TryGetValue(path, out var running))
			{
				if (!running.HasExited)
				{
					return true;
				}

				_loops.Remove(path);
			}

			return false;
		}
	}

	/// <summary>Stops every sound that is playing, one-shots and loops.</summary>
	public void StopAll()
	{
		lock (_gate)
		{
			foreach (var loop in _loops.Values)
			{
				Kill(loop);
			}

			_loops.Clear();
			foreach (var shot in _shots.Keys.ToArray())
			{
				Kill(shot);
			}

			_shots.Clear();
		}
	}

	public void Dispose() => StopAll();

	private Process Start(string path, int volume, bool loop)
	{
		var info = new ProcessStartInfo(Player)
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardInput = true,
		};
		foreach (var arg in new[] { "-nodisp", "-autoexit", "-loglevel", "quiet", "-volume", Math.Clamp(volume, 0, 100).ToString(System.Globalization.CultureInfo.InvariantCulture) })
		{
			info.ArgumentList.Add(arg);
		}

		if (loop)
		{
			info.ArgumentList.Add("-loop");
			info.ArgumentList.Add("0");
		}

		info.ArgumentList.Add(path);
		AudioOutput.CleanEnvironment(info);
		AudioOutput.Route(info, Output, _logger);
		var process = Process.Start(info) ?? throw new InvalidOperationException("The audio player did not start.");
		_logger.Information("Started {File} (loop: {Loop}, pid {Pid})", Path.GetFileName(path), loop, process.Id);
		return process;
	}

	private void Kill(Process process)
	{
		try
		{
			if (!process.HasExited)
			{
				process.Kill(entireProcessTree: true);
			}
		}
		catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
		{
			_logger.Debug(ex, "Could not stop a sound that already ended.");
		}
	}

	private static string? FindOnPath(string name)
	{
		foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries))
		{
			var candidate = Path.Combine(dir, name);
			if (File.Exists(candidate))
			{
				return candidate;
			}
		}

		return null;
	}
}
