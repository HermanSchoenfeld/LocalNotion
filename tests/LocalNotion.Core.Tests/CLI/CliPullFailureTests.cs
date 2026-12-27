// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using LocalNotion.CLI;
using LocalNotion.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core.Tests;

/// <summary>Verifies that a pull goes on past what fails, reports it, and that a sync tries it again.</summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
[EmptyUserSecrets]
public class CliPullFailureTests {

	private readonly Guid _good = Guid.Parse("11111111-1111-4111-8111-111111111111");

	private readonly Guid _bad = Guid.Parse("22222222-2222-4222-8222-222222222222");

	private readonly Guid _last = Guid.Parse("33333333-3333-4333-8333-333333333333");

	private string _root;

	/// <summary>Creates an empty repository without git.</summary>
	[SetUp]
	public async Task SetUp() {
		// The repository is closed again, because the command opens it.
		_root = Path.Combine(Path.GetTempPath(), "localnotion-pull-failure-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_root);
		using var repository = await LocalNotionRepository.CreateNew(_root, gitSettings: new GitSettings { Enabled = false });
		await repository.SaveAsync();
	}

	/// <summary>Deletes the repository.</summary>
	[TearDown]
	public void TearDown() {
		// Nothing outside the temporary folder is deleted.
		Assert.That(Path.GetFullPath(_root), Does.StartWith(Path.GetFullPath(Path.GetTempPath())));
		Directory.Delete(_root, true);
	}

	/// <summary>Checks that the objects after a failed one are pulled, and that the failure is listed last and changes the exit code.</summary>
	[Test]
	public async Task APullGoesOnPastAFailureAndListsItAtTheEnd() {
		// The second of three objects fails.
		var transport = new WorkspaceTransport { Failing = { [_bad] = new InvalidOperationException("The page has a shape nobody expected.") } };
		var (exitCode, output) = await Pull(Arguments(_good, _bad, _last), transport);

		// The last object was reached, and the list is the last thing written.
		Assert.That(transport.Asked, Is.EqualTo(new[] { _good, _bad, _last }));
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_INCOMPLETE));
		Assert.That(
			output.Trim().Split('\n')[^1],
			Does.Contain($"Failed to pull object '{_bad}'.").And.Contain("The page has a shape nobody expected.")
		);
	}

	/// <summary>Checks that a pull without failures says nothing of any and succeeds.</summary>
	[Test]
	public async Task APullWithoutFailuresSucceeds() {
		// Two objects, both there.
		var arguments = Arguments(_good, _last);
		var (exitCode, output) = await Pull(arguments, new WorkspaceTransport());
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK));
		Assert.That(output, Does.Not.Contain("Not everything could be pulled"));
		Assert.That(arguments.FailedObjects, Is.Empty);
	}

	/// <summary>Checks that the first failure ends a pull that is not fault tolerant.</summary>
	[Test]
	public async Task APullThatIsNotFaultTolerantEndsAtTheFirstFailure() {
		// The failure comes out of the command.
		var transport = new WorkspaceTransport { Failing = { [_bad] = new InvalidOperationException("Failed.") } };
		var arguments = Arguments(_good, _bad, _last);
		arguments.FaultTolerant = false;
		await Assert.ThatAsync(async () => await Pull(arguments, transport), Throws.InvalidOperationException);
		Assert.That(transport.Asked, Is.EqualTo(new[] { _good, _bad }));
	}

	/// <summary>Checks that an object which Notion cannot answer for is a failure, and not an unknown object.</summary>
	/// <param name="status">The status Notion answers with.</param>
	/// <param name="failed">Whether the pull fails.</param>
	[TestCase(HttpStatusCode.TooManyRequests, true)]
	[TestCase(HttpStatusCode.BadGateway, true)]
	[TestCase(HttpStatusCode.ServiceUnavailable, true)]
	[TestCase(HttpStatusCode.NotFound, false)]
	[TestCase(HttpStatusCode.BadRequest, false)]
	public async Task AnObjectThatNotionCannotAnswerForIsAFailure(HttpStatusCode status, bool failed) {
		// Notion answers "not found" for an object that is of another kind, which the pull then tries.
		var transport = new WorkspaceTransport { Failing = { [_bad] = new V1.NotionApiException(status, null, "Not now") } };
		var (exitCode, output) = await Pull(Arguments(_bad), transport);
		Assert.That(exitCode, Is.EqualTo(failed ? Constants.ERRORCODE_INCOMPLETE : Constants.ERRORCODE_OK));
		Assert.That(output.Contains("Unrecognized object"), Is.EqualTo(!failed));
	}

	/// <summary>Checks that cancelling ends a pull, and is not a failure of the object it was at.</summary>
	[Test]
	public async Task CancellingEndsThePull() {
		// The second object cancels the pull while it is asked for.
		using var cancellation = new CancellationTokenSource();
		var transport = new WorkspaceTransport { Asking = id => { if (id == _bad) cancellation.Cancel(); } };
		await Assert.ThatAsync(
			async () => await Pull(Arguments(_good, _bad, _last), transport, cancellation.Token),
			Throws.InstanceOf<OperationCanceledException>()
		);
		Assert.That(transport.Asked, Is.EqualTo(new[] { _good, _bad }));
	}

	/// <summary>Checks that a request which times out fails its object only.</summary>
	[Test]
	public async Task ARequestThatTimesOutFailsItsObjectOnly() {
		// The client reports a timeout as such, so that it is not taken for a cancellation.
		var transport = new WorkspaceTransport { Failing = { [_bad] = new TimeoutException("Notion did not answer in time.") } };
		var arguments = Arguments(_bad, _last);
		var (exitCode, _) = await Pull(arguments, transport);
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_INCOMPLETE));
		Assert.That(transport.Asked, Is.EqualTo(new[] { _bad, _last }));
		Assert.That(arguments.FailedObjects, Is.EqualTo(new[] { _bad }));
	}

	/// <summary>
	/// Checks that the commands run from a line that names no objects. The line gives them an empty list, which they read without asking whether it
	/// is there.
	/// </summary>
	[Test]
	public async Task CommandsRunFromALineThatNamesNoObjects() {
		// A pull of everything finds one page in the workspace and asks for it.
		string[] pullLine = ["pull", "--all", "--path", _root, "--key", "synthetic-key", "--render", "false"];
		Assert.That(Program.LocalNotionCommandLine.TryParse(pullLine, out Program.PullRepositoryCommandArguments pull, out var message), Is.True, message);
		var transport = new WorkspaceTransport { Found = [_good] };
		var (exitCode, output) = await Pull(pull, transport);
		Assert.That(exitCode, Is.Zero, output);
		Assert.That(transport.Asked, Is.EqualTo(new[] { _good }));

		// Rendering everything and removing nothing run the whole way from their lines, on a repository without pages.
		foreach (var line in new[] { new[] { "render", "--all", "--path", _root }, new[] { "remove", "--path", _root } }) {
			var (code, text) = await Capture(() => LocalNotionFramework.RunProgramAsync(line));
			Assert.That(code, Is.Zero, string.Join(" ", line) + Environment.NewLine + text);
		}
	}

	/// <summary>Checks that a sync's later polls read what changed and what failed, and nothing else of the earlier ones.</summary>
	[Test]
	public async Task ASyncTriesAFailedObjectAgainAndLeavesTheOthers() {
		// The first poll finds three objects, of which one fails. The second poll finds nothing, and the third is cancelled.
		using var cancellation = new CancellationTokenSource();
		var transport = new WorkspaceTransport { Failing = { [_bad] = new InvalidOperationException("Failed.") }, Found = [_good, _bad, _last] };
		var polls = new List<Guid[]>();
		var arguments = new Program.SyncRepositoryCommandArguments {
			Path = _root,
			APIKey = "synthetic-key",
			PullAll = true,
			Objects = [],
			Render = false,
			PollFrequency = 0
		};
		await Assert.ThatAsync(
			async () => await Capture(() => Program.ExecuteSyncCommandAsync(arguments, cancellation.Token, (_, _, _) => {
				// A gateway is created for every poll.
				if (polls.Count > 0)
					polls[^1] = transport.TakeAsked();
				polls.Add([]);
				if (polls.Count == 2)
					transport.Found = [];
				if (polls.Count == 3)
					transport.Failing.Clear();
				if (polls.Count == 4)
					cancellation.Cancel();
				return transport.CreateGateway();
			})),
			Throws.InstanceOf<OperationCanceledException>()
		);

		// The failed object is pulled again until it succeeds, in the third poll.
		Assert.That(polls[0], Is.EqualTo(new[] { _good, _bad, _last }));
		Assert.That(polls[1], Is.EqualTo(new[] { _bad }));
		Assert.That(polls[2], Is.EqualTo(new[] { _bad }));
		Assert.That(arguments.FailedObjects, Is.Empty);
		Assert.That(arguments.Objects, Is.Empty, "A poll's own objects would be read again by every later poll.");

		// Later polls read what was edited since the poll before, also after a failure.
		Assert.That(transport.Sorted, Is.EqualTo(new[] { false, true, true }));
	}

	/// <summary>Checks that a file that cannot be downloaded is skipped, and counts as a failure of the pull.</summary>
	[Test]
	public async Task AFileThatCannotBeDownloadedIsSkippedAndReported() {
		// An offline repository downloads files from anywhere, and nothing listens at the address.
		var root = Path.Combine(_root, "offline");
		Directory.CreateDirectory(root);
		using var repository = await LocalNotionRepository.CreateNew(root, pathProfile: LocalNotionPathProfile.Offline);
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/picture.png";
		listener.Stop();

		// The caller gets no file, and the pull knows of it.
		var orchestrator = new StandardSyncOrchestrator(new WorkspaceTransport().CreateGateway(), repository);
		var file = await orchestrator.DownloadFileAsync(url, _bad.ToString());
		Assert.That(file, Is.Null);
		Assert.That(orchestrator.Failures.Single().Description, Does.Contain(url));
	}

	/// <summary>
	/// Checks that a file whose server answers with an error is a failure of the pull, and that the answer is not stored as the file. On 14 December
	/// 2026 Notion's storage answered a lost favicon with a 404 and an XML error, which a pull stored as the PNG and every page then linked.
	/// </summary>
	[Test]
	public async Task AFileThatAnswersWithAnErrorIsNotStored() {
		// An offline repository downloads files from anywhere, and the address answers with a storage service's error.
		var root = Path.Combine(_root, "offline");
		Directory.CreateDirectory(root);
		using var repository = await LocalNotionRepository.CreateNew(root, pathProfile: LocalNotionPathProfile.Offline);
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/picture.png";
		const string body = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Error><Code>NoSuchKey</Code></Error>";
		var server = AnswerOnce(listener, $"HTTP/1.1 404 Not Found\r\nContent-Type: application/xml\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}");

		// The caller gets no file, the pull knows of it, and the repository holds nothing.
		var orchestrator = new StandardSyncOrchestrator(new WorkspaceTransport().CreateGateway(), repository);
		var file = await orchestrator.DownloadFileAsync(url, _bad.ToString());
		await server;
		Assert.That(file, Is.Null);
		Assert.That(orchestrator.Failures.Single().Description, Does.Contain(url));
		Assert.That(orchestrator.Failures.Single().Error.Message, Does.Contain("404"));
		Assert.That(repository.Resources.OfType<LocalNotionFile>(), Is.Empty);
	}

	/// <summary>Answers one request with a response, and closes the connection.</summary>
	/// <param name="listener">The listener the request comes to.</param>
	/// <param name="response">The whole response, headers and body.</param>
	private static async Task AnswerOnce(TcpListener listener, string response) {
		// The request ends with an empty line.
		using var client = await listener.AcceptTcpClientAsync();
		await using var stream = client.GetStream();
		var request = new System.Text.StringBuilder();
		var buffer = new byte[1024];
		while (!request.ToString().Contains("\r\n\r\n")) {
			var read = await stream.ReadAsync(buffer);
			if (read == 0)
				break;
			request.Append(System.Text.Encoding.ASCII.GetString(buffer, 0, read));
		}
		await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(response));
	}

	/// <summary>Creates the arguments of a pull.</summary>
	/// <param name="objects">The objects to pull.</param>
	private Program.PullRepositoryCommandArguments Arguments(params Guid[] objects)
		=> new() { Path = _root, APIKey = "synthetic-key", Objects = objects, Render = false };

	/// <summary>Pulls, and returns the exit code and the output.</summary>
	/// <param name="arguments">The arguments.</param>
	/// <param name="transport">The workspace to pull from.</param>
	/// <param name="cancellationToken">Cancels the pull.</param>
	private static Task<(int ExitCode, string Output)> Pull(
		Program.PullRepositoryCommandArguments arguments,
		WorkspaceTransport transport,
		CancellationToken cancellationToken = default
	) => Capture(() => Program.ExecutePullCommandAsync(arguments, cancellationToken, (_, _, _) => transport.CreateGateway()));

	/// <summary>Runs a command, and returns its exit code and its output.</summary>
	/// <param name="command">The command.</param>
	private static async Task<(int ExitCode, string Output)> Capture(Func<Task<int>> command) {
		// The console is shared, which is why the fixture does not run beside others.
		using var output = new StringWriter();
		var original = Console.Out;
		Console.SetOut(output);
		try {
			return (await command(), output.ToString());
		} finally {
			Console.SetOut(original);
		}
	}

	#region Inner Types

	/// <summary>A workspace whose objects are all in the trash, so that pulling one is a single request.</summary>
	private sealed class WorkspaceTransport : NotionFixtureTransport {

		private readonly List<Guid> _asked = new();

		private readonly List<bool> _sorted = new();

		/// <summary>The objects that fail, and with what.</summary>
		public Dictionary<Guid, Exception> Failing { get; } = new();

		/// <summary>The objects that a search finds.</summary>
		public Guid[] Found { get; set; } = [];

		/// <summary>Called when an object is asked for.</summary>
		public Action<Guid> Asking { get; init; } = _ => { };

		/// <summary>The objects asked for, in order.</summary>
		public Guid[] Asked => _asked.ToArray();

		/// <summary>Whether each search asked for the newest objects first, as a later poll of a sync does.</summary>
		public bool[] Sorted => _sorted.ToArray();

		/// <summary>Returns the objects asked for and forgets them.</summary>
		public Guid[] TakeAsked() {
			// The next poll starts with none.
			var asked = Asked;
			_asked.Clear();
			return asked;
		}

		/// <inheritdoc />
		protected override Task<object> AnswerGetAsync(string uri, CancellationToken cancellationToken) {
			// An object is asked for as a block first, and then as a data source.
			var id = Guid.Parse(uri.Split('/')[^1]);
			if (uri.StartsWith("/v1/blocks/", StringComparison.Ordinal)) {
				_asked.Add(id);
				Asking(id);
			}
			cancellationToken.ThrowIfCancellationRequested();
			if (Failing.TryGetValue(id, out var error))
				throw error;
			return Answer(new ChildPageBlock { Id = id.ToString(), InTrash = true });
		}

		/// <inheritdoc />
		protected override Task<object> AnswerPostAsync(string uri, JObject body, CancellationToken cancellationToken) {
			// Only a search posts.
			cancellationToken.ThrowIfCancellationRequested();
			Assert.That(uri, Is.EqualTo("/v1/search"));
			_sorted.Add(body["sort"] != null);
			var edited = DateTime.UtcNow.AddHours(1);
			var pages = Found.Select(id => (ISearchResponseObject)new Page { Id = id.ToString(), LastEditedTime = edited, Parent = new WorkspaceParent() });
			return Answer(new PaginatedList<ISearchResponseObject> { Results = pages.ToList(), HasMore = false });
		}
	}

	#endregion
}
