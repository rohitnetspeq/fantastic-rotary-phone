namespace ATOGRegistration.Shared.Exceptions
{
    /// <summary>
    /// An upload was refused by the upload checks (type, size, folder or the security scan). The message is worded for
    /// the user and may be shown as is. Derives from <see cref="ArgumentException"/>, which callers already handle.
    /// </summary>
    public class UploadRejectedException : ArgumentException
    {
        public UploadRejectedException(string message) : base(message)
        {
        }
    }
}
