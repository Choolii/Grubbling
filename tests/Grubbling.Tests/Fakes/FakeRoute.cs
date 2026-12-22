using System.Net;

namespace Grubbling.Tests.Fakes;

// What a fake answers for one path, such as a 404 for an unknown entity. Several answers are given in order,
// and the last one repeats. Keep one FakeRoute per path, so the order holds across requests.
public sealed class FakeRoute
{
    readonly Queue<(HttpStatusCode Status, string Body)> answers = new();

    // Every body is answered with the same status.
    public FakeRoute(HttpStatusCode status, params string[] bodies)
        : this(bodies.Select(body => (status, body)).ToArray())
    {
    }

    // Each answer has its own status, for routes that fail once and then succeed.
    public FakeRoute(params (HttpStatusCode Status, string Body)[] givenAnswers)
    {
        if (givenAnswers.Length == 0)
        {
            throw new ArgumentException("A route needs at least one answer.", nameof(givenAnswers));
        }

        Replace(givenAnswers);
    }

    // Runs once, before the next answer. A test uses it to change the home while a request is being answered, such as
    // pausing an instruction in the middle of a planning pass.
    public Func<Task>? BeforeAnswer { get; set; }

    public async Task RunBeforeAnswerOnceAsync()
    {
        var hook = BeforeAnswer;
        BeforeAnswer = null;

        if (hook is not null)
        {
            await hook();
        }
    }

    public (HttpStatusCode Status, string Body) Next()
    {
        if (answers.Count > 1)
        {
            return answers.Dequeue();
        }

        return answers.Peek();
    }

    // Changes what the route answers from now on, with status 200. A test uses it to change the fake home between calls.
    public void Replace(params string[] bodies)
    {
        Replace(bodies.Select(body => (HttpStatusCode.OK, body)).ToArray());
    }

    public void Replace(params (HttpStatusCode Status, string Body)[] givenAnswers)
    {
        answers.Clear();
        foreach (var answer in givenAnswers)
        {
            answers.Enqueue(answer);
        }
    }
}
