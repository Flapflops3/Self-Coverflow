internal static class Edition
{
#if LOCAL_FILES
    const string Base="CoverShelf-Local", Flavor="-Local";
#else
    const string Base="CoverShelf", Flavor="";
#endif
#if ENGLISH
    internal const string Profile=Base+"-EN", Locale="en-US", Suffix=Flavor+"-EN";
    internal static string Text(string chinese,string english) { return english; }
#else
    internal const string Profile=Base, Locale="zh-CN", Suffix=Flavor;
    internal static string Text(string chinese,string english) { return chinese; }
#endif
}
