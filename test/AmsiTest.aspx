<%@ Page Language="C#" %>
<%--
    Test page: loads an assembly from bytes inside w3wp.
    Copy to a test site, request /AmsiTest.aspx, then check captures.tsv.
    Delete it after testing: it is exactly the pattern web shells use.
--%>
<script runat="server">
    protected void Page_Load(object sender, EventArgs e)
    {
        string path = typeof(System.Uri).Assembly.Location;  // System.dll, IL-only
        byte[] bytes = System.IO.File.ReadAllBytes(path);
        System.Reflection.Assembly asm = System.Reflection.Assembly.Load(bytes);
        Response.ContentType = "text/plain";
        Response.Write("Loaded " + asm.FullName + " from " + bytes.Length + " bytes in pid " +
                       System.Diagnostics.Process.GetCurrentProcess().Id);
    }
</script>
