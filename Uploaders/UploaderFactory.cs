using System;

namespace Screens.Uploaders
{
    class UploaderFactory
    {
        public static Uploader Create(UploaderType type)
        {
            switch (type)
            {
                case UploaderType.Imgur:
                    return new ImgurUploader();
                default:
                    throw new NotImplementedException();
            }
        }
    }
}