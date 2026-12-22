using Grubbling.Llm;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Rules;

public sealed class FollowUpLinesTests
{
    [Fact]
    public void FirstMessage_IsLeftOut_AndTheQuestionsAndAnswersAreKept()
    {
        var instruction = new Instruction
        {
            Conversation =
            [
                ChatMessage.User("Heat the floor"),
                ChatMessage.Assistant("Which heater do you mean?\nAt what time should it be ready?"),
                ChatMessage.User("The floor one, at 06:30")
            ]
        };

        var lines = FollowUpLines.Of(instruction);

        Assert.Equal(
            [
                new ConversationLine(ConversationSpeaker.Ai, "Which heater do you mean?"),
                new ConversationLine(ConversationSpeaker.Ai, "At what time should it be ready?"),
                new ConversationLine(ConversationSpeaker.You, "The floor one, at 06:30")
            ],
            lines);
    }

    [Fact]
    public void NoFollowUp_GivesNoLines()
    {
        var instruction = new Instruction { Conversation = [ChatMessage.User("Floor heat on at 06:30")] };

        Assert.Empty(FollowUpLines.Of(instruction));
    }

    [Fact]
    public void BlankLines_AreSkipped_AndTextIsTrimmed()
    {
        var instruction = new Instruction
        {
            Conversation =
            [
                ChatMessage.User("Heat the floor"),
                ChatMessage.Assistant("\n  Which heater?  \n\n")
            ]
        };

        var lines = FollowUpLines.Of(instruction);

        Assert.Equal([new ConversationLine(ConversationSpeaker.Ai, "Which heater?")], lines);
    }
}
