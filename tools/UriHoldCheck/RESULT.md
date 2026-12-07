# UriHoldCheck result

The output of `dotnet run --project tools/UriHoldCheck -- --count 1000000 --seed 20261207` (`vectors/README.md` says what the pass test is and what the lines below mean).

```text
platforms: .NET SDK 11.0.100; .NET 11.0.0; java openjdk version "21.0.13.1" 2026-11-17; dart Dart SDK version: 3.14.0 (stable) (Wed Nov 4 16:28:39 2026 -0800) on "linux_x64"
urihold: 1000000 texts of the grammar, seed 20261207, 520 scheme names (499 accepted by the grammar, 21 excluded and shown below)
dotnet: 1000000 held, 0 not held
java: 1000000 held, 0 not held
dart: 1000000 held, 0 not held

Exclusions (outside the grammar): per sample text, each platform as built (+) or not (-), 'held' or the reasons the pass test fails
  scheme of one character: a platform fails
    a://b                                        dotnet+ (scheme is 'file'; host is '') | java+ held | dart+ held
    x://h:1/p                                    dotnet+ (scheme is 'file'; host is ''; port is -1) | java+ held | dart+ held
    A://B                                        dotnet+ (scheme is 'file'; host is '') | java+ held | dart+ held
  scheme of more than 1,024 characters (the limit of 64 is a choice of the grammar; .NET fails above 1,024): a platform fails
    aaaaaaaaaaaaaaaaaaaa..(1029 bytes)           dotnet+ held | java+ held | dart+ held
    aaaaaaaaaaaaaaaaaaaa..(1030 bytes)           dotnet- (not built) | java+ held | dart+ held
  empty port: a platform fails
    ab://h:/                                     dotnet+ (host is '') | java+ held | dart+ held
    x1://h:/p                                    dotnet+ (host is '') | java+ held | dart+ held
  port above 65535: a platform fails
    http://h:65536/                              dotnet- (not built) | java+ held | dart+ held
    ws://h:99999/                                dotnet- (not built) | java+ held | dart+ held
  user name: a platform fails
    net.tcp://u@h/                               dotnet- (not built) | java+ held | dart+ held
    http://u@h/                                  dotnet+ held | java+ held | dart+ held
  percent-encoded host: a platform fails
    http://a%41/                                 dotnet- (not built) | java+ held | dart+ (host is 'aa')
    ftp://%41/                                   dotnet- (not built) | java+ held | dart+ (host is 'a')
  underscore at the start of a host: a platform fails
    net.tcp://_a/                                dotnet- (not built) | java+ held | dart+ held
    http://a_b/                                  dotnet+ held | java+ held | dart+ held
  IPvFuture host: a platform fails
    http://[v1.x]/                               dotnet- (not built) | java- (not built) | dart+ (host is '[v1.x]')
    ws://[V1.x]/                                 dotnet- (not built) | java- (not built) | dart- (not built)
  scheme data (lower, upper and capitalized case): a platform fails
    data://h/                                    dotnet+ held | java+ held | dart- (not built)
    data://h:1/p                                 dotnet+ held | java+ held | dart- (not built)
    data://[::1]/                                dotnet+ held | java+ held | dart- (not built)
    DATA://h:1/p                                 dotnet+ held | java+ held | dart- (not built)
    Data://h:1/p                                 dotnet+ held | java+ held | dart- (not built)
  scheme file (lower, upper and capitalized case): a platform fails
    file://h/                                    dotnet+ held | java+ held | dart+ held
    file://h:1/p                                 dotnet- (not built) | java+ held | dart+ held
    file://[::1]/                                dotnet+ held | java+ held | dart+ held
    FILE://h:1/p                                 dotnet- (not built) | java+ held | dart+ held
    File://h:1/p                                 dotnet- (not built) | java+ held | dart+ held
  scheme mailto (lower, upper and capitalized case): a platform fails
    mailto://h/                                  dotnet+ (host is '') | java+ held | dart+ held
    mailto://h:1/p                               dotnet+ (host is ''; port is 25) | java+ held | dart+ held
    mailto://[::1]/                              dotnet+ (host is '') | java+ held | dart+ held
    MAILTO://h:1/p                               dotnet+ (host is ''; port is 25) | java+ held | dart+ held
    Mailto://h:1/p                               dotnet+ (host is ''; port is 25) | java+ held | dart+ held
  scheme net.pipe (lower, upper and capitalized case): a platform fails
    net.pipe://h/                                dotnet+ held | java+ held | dart+ held
    net.pipe://h:1/p                             dotnet- (not built) | java+ held | dart+ held
    net.pipe://[::1]/                            dotnet+ held | java+ held | dart+ held
    NET.PIPE://h:1/p                             dotnet- (not built) | java+ held | dart+ held
    Net.pipe://h:1/p                             dotnet- (not built) | java+ held | dart+ held
  scheme news (lower, upper and capitalized case): a platform fails
    news://h/                                    dotnet+ (host is '') | java+ held | dart+ held
    news://h:1/p                                 dotnet+ (host is ''; port is -1) | java+ held | dart+ held
    news://[::1]/                                dotnet+ (host is '') | java+ held | dart+ held
    NEWS://h:1/p                                 dotnet+ (host is ''; port is -1) | java+ held | dart+ held
    News://h:1/p                                 dotnet+ (host is ''; port is -1) | java+ held | dart+ held
  scheme uuid (lower, upper and capitalized case): a platform fails
    uuid://h/                                    dotnet+ (host is '') | java+ held | dart+ held
    uuid://h:1/p                                 dotnet+ (host is ''; port is -1) | java+ held | dart+ held
    uuid://[::1]/                                dotnet+ (host is '') | java+ held | dart+ held
    UUID://h:1/p                                 dotnet+ (host is ''; port is -1) | java+ held | dart+ held
    Uuid://h:1/p                                 dotnet+ (host is ''; port is -1) | java+ held | dart+ held
  scheme vsmacros (lower, upper and capitalized case): a platform fails
    vsmacros://h/                                dotnet+ held | java+ held | dart+ held
    vsmacros://h:1/p                             dotnet- (not built) | java+ held | dart+ held
    vsmacros://[::1]/                            dotnet+ held | java+ held | dart+ held
    VSMACROS://h:1/p                             dotnet- (not built) | java+ held | dart+ held
    Vsmacros://h:1/p                             dotnet- (not built) | java+ held | dart+ held
urihold: every platform held every text, every exclusion has evidence
```
