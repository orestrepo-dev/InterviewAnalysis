namespace InterviewOverlay.UI;

internal sealed class AnswerReadingState
{
    public bool FollowLatest { get; private set; } = true;
    public int Count { get; private set; }
    public int CurrentIndex { get; private set; } = -1;

    public void AnswerArrived()
    {
        Count++;
        Resume(); // Each new question takes priority over browsing older answers.
    }

    public void Pause() => FollowLatest = false;

    public void Resume()
    {
        FollowLatest = true;
        CurrentIndex = Count - 1;
    }

    public int Navigate(int direction)
    {
        Pause();
        if (Count == 0) return -1;
        CurrentIndex = Math.Clamp(CurrentIndex + direction, 0, Count - 1);
        return CurrentIndex;
    }

    public void Clear()
    {
        Count = 0;
        Resume();
    }
}
