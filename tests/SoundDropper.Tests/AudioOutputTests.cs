using NUnit.Framework;

namespace SoundDropper.Tests;

[TestFixture]
public sealed class AudioOutputTests
{
	private static readonly string[] Ports =
		["DAW:in10", "DAW:in2", "DAW:in1", "DAW:in9", "alsa_output.card:playback_FL", "Midi-Bridge:port", "Mixer:in1"];

	private static readonly string[] Expected = ["DAW: in1 + in2", "DAW: in9 + in10", "Mixer: in1"];

	[Test]
	public void App_inputs_are_paired_in_number_order_without_hardware_or_midi()
	{
		var pairs = AudioOutput.Pair(Ports, []);

		Assert.That(pairs.Select(pair => pair.Label), Is.EqualTo(Expected));
		Assert.That(pairs[1].Value, Is.EqualTo("ports:DAW:in9|DAW:in10"));
	}
}
