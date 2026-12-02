using System.Text.Json.Nodes;
using Jason.Contracts.Feedback;

namespace Jason.Contracts.Tests.Feedback;

/// <summary>
/// Where an item goes when it cannot be sent for the person: the public place they post it in themselves, chosen by its
/// kind alone, and what is said about that place.
/// </summary>
public sealed class FeedbackHandOverTests
{
    /// <summary>
    /// Catches a problem sent anywhere but the problem form, its version or platform left empty or unencoded, an idea or
    /// a question sent to the form, or a kind the contract publishes with no place.
    /// </summary>
    [Fact]
    public void A_problem_goes_to_the_problem_form_with_its_version_and_platform_and_an_idea_or_a_question_to_the_discussions()
    {
        var problem = FeedbackHandOver.For("problem", "0.53.0", "Ubuntu 24.04 x64");
        var idea = FeedbackHandOver.For("idea", "0.53.0", "Ubuntu 24.04 x64");
        var question = FeedbackHandOver.For("question", "0.53.0", "Ubuntu 24.04 x64");

        Assert.Equal(FeedbackHandOver.ProblemFormPlace, problem.Place);
        Assert.Equal(PublicRepository.Url + "/issues/new?template=problem.yml&version=0.53.0&platform=Ubuntu%2024.04%20x64", problem.Link);
        Assert.True(problem.AsksForDoctorFile);
        Assert.Equal((FeedbackHandOver.DiscussionsPlace, PublicRepository.Discussions, false), (idea.Place, idea.Link, idea.AsksForDoctorFile));
        Assert.Equal((FeedbackHandOver.DiscussionsPlace, PublicRepository.Discussions, false), (question.Place, question.Link, question.AsksForDoctorFile));

        var kinds = ((JsonArray)FeedbackCatalog.Find("feedback.send")!.InputSchema["properties"]!["kind"]!["enum"]!).Select(kind => (string)kind!);
        Assert.Equal(kinds, FeedbackContract.Kinds);
    }

    /// <summary>
    /// Catches the words about the place drifting from the data: every place said to be public, and only the form's
    /// words asking for the diagnostic file, made without the journal's entries.
    /// </summary>
    [Fact]
    public void Every_place_is_said_to_be_public_and_only_the_form_asks_for_the_plain_doctor_file()
    {
        var problem = FeedbackHandOver.For("problem", "0.53.0", "macOS 15.1 arm64");
        var idea = FeedbackHandOver.For("idea", "0.53.0", "macOS 15.1 arm64");

        Assert.Contains(FeedbackHandOver.PublicNote, problem.Notes);
        Assert.Contains(FeedbackHandOver.PublicNote, idea.Notes);
        Assert.Contains(FeedbackHandOver.DoctorFileNote, problem.Notes);
        Assert.DoesNotContain(FeedbackHandOver.DoctorFileNote, idea.Notes);
        Assert.Contains("jason doctor", FeedbackHandOver.DoctorFileNote, StringComparison.Ordinal);
        Assert.Contains("without --include-journal", FeedbackHandOver.DoctorFileNote, StringComparison.Ordinal);
    }
}
