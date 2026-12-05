using System;
using System.Collections.Generic;

namespace ProjectArtOfAll.Core.Util
{
    /// <summary>
    /// 按汉字/英文/数字的拼音首字母 a-z 排序：首字相同则顺延比较后续字符，
    /// 内置完整 U+4E00..U+9FA5 首字母查表，不依赖运行平台的区域文化数据。
    /// </summary>
    public static class PinyinSort
    {
        private const int CjkStart = 0x4E00;
        private const int CjkEnd = 0x9FA5;

        public static IComparer<string> Comparer { get; } = new PinyinStringComparer();

        public static int Compare(string left, string right)
        {
            string a = left ?? string.Empty;
            string b = right ?? string.Empty;

            int i = 0;
            int j = 0;
            while (true)
            {
                char ka = NextKey(a, ref i);
                char kb = NextKey(b, ref j);
                if (ka == '\0' && kb == '\0')
                {
                    break;
                }

                if (ka == '\0')
                {
                    return -1;
                }

                if (kb == '\0')
                {
                    return 1;
                }

                if (ka != kb)
                {
                    return ka < kb ? -1 : 1;
                }
            }

            return string.CompareOrdinal(a, b);
        }

        public static string InitialsOf(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            char[] buffer = new char[text.Length];
            int count = 0;
            int index = 0;
            while (true)
            {
                char key = NextKey(text, ref index);
                if (key == '\0')
                {
                    break;
                }

                buffer[count++] = key;
            }

            return new string(buffer, 0, count);
        }

        private static char NextKey(string text, ref int index)
        {
            while (index < text.Length)
            {
                char ch = text[index++];
                if (TryGetKey(ch, out char key))
                {
                    return key;
                }
            }

            return '\0';
        }

        private static bool TryGetKey(char ch, out char key)
        {
            if (ch >= CjkStart && ch <= CjkEnd)
            {
                key = InitialTable[ch - CjkStart];
                return true;
            }

            if (ch >= 'a' && ch <= 'z')
            {
                key = ch;
                return true;
            }

            if (ch >= 'A' && ch <= 'Z')
            {
                key = (char)(ch - 'A' + 'a');
                return true;
            }

            if (ch >= '0' && ch <= '9')
            {
                key = ch;
                return true;
            }

            if (ch >= 'ａ' && ch <= 'ｚ')
            {
                key = (char)(ch - 'ａ' + 'a');
                return true;
            }

            if (ch >= 'Ａ' && ch <= 'Ｚ')
            {
                key = (char)(ch - 'Ａ' + 'a');
                return true;
            }

            if (ch >= '０' && ch <= '９')
            {
                key = (char)(ch - '０' + '0');
                return true;
            }

            if (ch == '〇')
            {
                key = 'l';
                return true;
            }

            key = '\0';
            return false;
        }

        private sealed class PinyinStringComparer : IComparer<string>
        {
            public int Compare(string x, string y)
            {
                return PinyinSort.Compare(x, y);
            }
        }

        private static readonly string InitialTable =
            "ydkqsxswzssxjbymgcczqpssqbycdscdqldylybssjgyzzjjfgcclzdbwdwzjljpfyynwjjtmyhzwzhflyppqhgccyyzmjqyxxgjxhsdsjnjjsmhmlzrxyfs"
          + "ngsyczqzggllyjldyzssecykyyhqwjssggyxyqyjwwkdjhychmyxjtlxjyqbyxdldwrdjjwysrldzjpcbzjjbrcftlbczstzfxxdhtrqggbdlyccscymmrfc"
          + "yjzpwwjjyfcrwfdfzqpyddwyxkyjawjffxjpsfnzyhhycyswccyqsclcxxwzcxnbgnnxbxlzsqcbsgpysyzdhmdzbqbzcwdzzyytzhbtsyyfzgntnxqywqsk"
          + "bphhlxgybfmjebjhhgqtjcysxstkzglyckglysmzxyalmeldccxgzyrcxsdltjzcqkcnnjwhjczzcqljdtstbnxbtyxceqxgkwjyflzqlyhjxspsfxlmpbyq"
          + "xxxydjczylllsjxfhjxpjbcffyabyxbhczbjyzlwlczggbtssmdtjcxpthyqtgjjscqfzkjzjqnlzwlslhdzbwjncjzyzsqnycqyrzcjjwybrtwpyftwexcs"
          + "kdzctbyhyzcyyjxzcfbzzmjyxxcdczottbzljwfckszsxfyrlnygmbdthjxsjjccsbxrytsyfbjdztgbcnclcyczbsacyzqscjcshzqydxlbpjllmqxtydzx"
          + "sqjtzpxlcglqdcwjbhctdjjsfxyejjtlbgxsxjmyjjqpfzasyjncydjxkjcdjszcbartcclyjqmwnqnclllkbybzzsyhqcltwlccrthllzntylnewyzyxczx"
          + "xgdkdmtcedejtsyyskdkdfksdkjghrwnqlybglxjlgtgxbqjdzfyjsjyjctmqnymgrcjczgjmzmgxmpryxkjnymsgmzjymkmfxmldtgfbhcjhkylpfmdxlqj"
          + "jsmtqgzsjlqdldgjycalcmzcsdjllnxdjffffjczfmzffpfkhkgdpqxktacjdhhzddcrrcfqyjkqccwjdxhwjlyllzgcfcqdsmlzpbjjplsbcjggdckkdezs"
          + "qsckjgcgkdjtjllzycxklqscgjcltfpcqczgwbjdlsdjjbyjhsjddwgfsjgdkccczllpspkjgqjhzzljplgjgjjthjjyjzczmlzlyqbgjwmljklzdznjqsyz"
          + "mljlljkywxmkjlhskjgbmclyymkxjqlbmllkmdxxkwyxwslmlpsjqqjqxyjfjtjdxmxxllcxqbsyjbgwywxggbcyxpjtgpepfgdjgbhbnsfjyzjkjkhxqfgq"
          + "ckfhygkhdkllsdjqxpqykybnqsxqnszswhbsxwhxwbzzxdmndjblbgbbzklylxgwxdjwaqzmywsjqlcjxxjqkjeqxscyetlzhlyyysdzptqyzcmtlshtzcfy"
          + "cyxyljsdcjjagyslcllyyysglqqqeldxzsccccadycjysfsjbfrlszqsbxjpsjwsdrckgjlgdkzjzbdktcsyqpyhstcldjlhmxmcgxyzhjdctmhltxzxylam"
          + "ohyjcltyfbqqjbfbdfehtksqhzywwcnjxcdwhhwgyjlegwdqcwgfjhcsntmydolbygwqwesjpmnmlqydzsztxycpzgcwxhngpyhshmdqjhztdppbfyhzhhjy"
          + "fdzwkgkzbldntsxhqeegzxylzmmzyjzgxzxhhkhtxexxwylyapsthxdwhzydpxagkydxbhnhxkdfjnmyhyltmgocslnzhkxxlbzzlbmlsfbhhgsgyyggbhsc"
          + "yajtywlxtzqcwzydqdqmmgdqllszhlsjzwfyhqswscelqazynytlsxthaznkzzsdhlacqzwwcdgqqtddwzbcchyqzflxpslzqgpzsznglydqcbdlxjtctajd"
          + "kywnsyzljhhdzcwnyyzywmhychhyxhjkcwsxhdyxlyscqydbclyzwmypbkxyjlkzhtyhaxqsyshxasmchkdscrsgjpwxsgzjlwwschslhsqnhzsngndaqtba"
          + "alzzmsstdqjcjktscjaxplggxhhgoxzcxpdmmhldgtybysjmxhmrzplxjzckzxshmlqxctdhxezfchzccdykcjyxqhlxdhypjqxnlsyydzozjnhxqezysjya"
          + "yxgypdgxddxsppyzndlthrhxydxzjjhtcxmctlhpynyhmhzllhnxmylllmdcppxhmxdkycyrdltxjchhznxzlcclylnzsxzjzzlnnllwhyqsnjhxynttdkyj"
          + "pychhyegkcttwlgqslggtgtygyhpyhylqyqgcwyqkpyyyttttlhyhlltyttsplkjzwgywgpydqqzzdqxskcqnmjjzzbxyqfjrtffbtkhzkbjdjjkdxjtlbwf"
          + "zpbtkqtztgpdgntpjyfalqmkgxbdclzfhzclllladpmxdjhlcclgyhdzfgyddgcyyfgydxkssebdhykdkdkhnaxxybfbyyhxcqgaffqyjjdmljcsjzllpchb"
          + "sxgjyndybyqspqwjlzktddtaccbkzdyzypjzqsjnkktknjdjgyepgtlfyqkasdntcyhblwdzhbbydmjrygkzyheyybcmcdtyfzjjhgcjplxhldwxjjkytcyk"
          + "sssmtwcttqzlpbszdtwzxgzagyktywxlhlcpbclloqmmzsslcmbjcszzkydczjgqjdsmcytzqqlwzqzxssbpkdfqmddzdsddtdwfhtdyzjyqjqkypbdjyybt"
          + "ljhdrqxlxhaydhrjlklytwhllrllrcxylbwsrszzsymkzzhhkyhxksmdsyzgcjfbzbsqlfcxxxnxkxwymsddyqwggqmmyhcdzttfgyyhgsbttybykjdhkyjb"
          + "elhdypjqnfxfdqkzhqkzbyjtzbxhfdxbdaswpawajldyjsfhblcnndnqjtjnchxfjsrfwhzfmdrfjyjwzpdjkzyjymfcjznynxfbytfyfwygdbnzzzdnytxy"
          + "emmqbsqehxfzmbmflzzsrsymjgsxwzjsprydjsjgxhjjgljjynzzjxhgxkymlpeyycxysgqzswhwlyrjlpxslcxmfsmwkcctnxnynbsjszhdzeptxmwywxyy"
          + "sywlxjqzqxzdclaeelmcpjpclwbxsqhfwwtffjtnqjhjqdxhwlbyzcfjlalkyyjldxhhycstdywnrjyxywdrmdrqhwqcmfjdyzmhmayxjwmyzqsxdlmrspww"
          + "chajbxygcypxyyrrclmpamgkqjszyjrmyjsnxtplnbappypylxmyzkynldgyjzczhnlmzhhanqmpgwqdzmxxmllhgdzxyhxkrxycjmffxyhjfsbssqlxxndy"
          + "cannmtcjcyprrnytyqnyymbmsxndlylysljrlxyshqmllyzlzjjjkyzzcsfbzxxmstbjgnxyzhlsnmcqscyznfzlxbrnnnylbnrtgzqysajswryhyjzmzdhz"
          + "gzdwybsscskxsyhytsxgcjgxzzdhyxjscrhmkkbsczjyjymkqhzjfnbhmqhysnjnzybknqmcjgqhwlsnzswxkhljhyybqcbfcdsxdldspfzfskjjzwzxsddx"
          + "jseeegjscssmgclxxkyyyllymwwwgydkzjgggtggsycknjwnjpcxbjjtqtjwdsspjxzxnzxwmelptfsxtllxcljxjjljsxctnswxlehhhyqrwhsycsqyybya"
          + "ywjejqfwqcqqcjqgxaldbzzyjgkgxpltqyfxjltpadkyqhpmatlcpdhkxmtxybhklefxdleegqdymsawhzmljdwyqxlyjzljeeyxbqqffnlyxrdsctgjgxyy"
          + "lkllxqkcctlhjlqmkkzgcyygllljdzgydhzwxpysjbzkdzgyzzhywyfqytyzszyezklymhjjhtsmqmyzlkyywzcsrkqyqltdxwctrjalwskzwbdcqyncjsrs"
          + "zjlkcdcdtlzzzacqqczddxyplxcbqjylzllljddzqjyjyjzyxnyyynxjxkxdazwyrdljyyynjlglldyxjcykywnqcclddnyyykyckczhjxcclgzqjgjwpbcq"
          + "qjysbzzxyjxjbxjfzbsbdsfnsfpzxhdwztdmpptflzzbzdmyypqjrsdzsqzsqxbdgcpzjwdwcsqzgmdhzxmwwfybpdgphtmjthzsmmbgzmbzjcfzhfcbbzmq"
          + "cfmbcmcjxlgpnjbbxgyhyyjgptzgzmqbqtcgybjxlwzkydpdymgcftpfxyztzxdzxtgkmtybbclbjaskytssqyymscxfjewlsllszbqjjjaklyldlycctsxm"
          + "cwfgkkbqxlllljyxtyltyxytdpjhnhgnkbyqnfjyyzbyyessessgdyhfhwdcjbsdzztfdmxhcnjzymjwsryjdzjqpdqbbstjggfbkjbxdkjhmkwjjjgdllth"
          + "zhhyyyyyysxwtyyyccbdbpypzycczyjpzywcbdlfwzcwjdxxhyhlhwczxjtcxlcdpxdjczczlyxjjsjbhfxwpywxzptdzzbdccyhjhmlxbqxsbylrddgjrrc"
          + "tttgytczwmxfytmwzcwjwxjywcskybzqccttqnhxnwxxkhkfhtswoccjybcmpzzykbnnzpbtghjdlsyddydyfjpxyngfxbyqxcbhxcpsxtyzdmzysnxsxlhk"
          + "mzxlthdhkghxjsshqyhhcjyxglhzxcsnhekdtgqxqypkdhextykcnymyyjbkqyyyjxzlthhqtbyqhxbmyhsqckwwyllhcyylnneqxqwmcfbdccmljggxdqkt"
          + "lxkgnqcdgzjwyjjlyhhqtttnwchhxcxwherzjydjccdbqcdgdnyxzdhcqrxcbhztqcbxwgqwyybxhmbymyqdyecmqkyaqyrgysslfykkqgyssqyshjgjcnxk"
          + "zycxsbkyxhyylstycxqthysmgscpmmgcccccmtztasmgqzjhklosqylswtmqsyqkdzljqqyplcycztcqqpbbqjzclpkhqcyyxxdtdddsjcjffllchqxmjlwc"
          + "jcxtspycxndtjshjwhdqqjskxyamylsjhmlalykxcyydmnmdqmlmcznnyybzkkyflmcscmlhxrcjjhsylnmtjzgzgywjxsrxcwjgjqhqzdqjdzjjzkjkgdzq"
          + "gjjyjylxzxxcdqhhheytmhlfsbdjjyyshfystczqlpbdrfrztzdkykgscygkwdqzrkmsynbcrcqbjyfaxpzzedzcjykbcgwgyjbqszywnyszptdkzpfpbazt"
          + "klqjhbbzpnbptyzzybhnydcpjmmcycqmcjfzzdcmnlfpbplngqjtbttajzpzbbdnjkljqylnbzqhksjznggqsczkcxchpzsnbcgzgddzqanzgjkdrtlzldwj"
          + "ljzlywtxndjzjhxyasncbgtzcsskmnjbjytyswxcfjwjjtkhtzplbhsnjzsyjbwbzyzlsslsbjhdwwqpslmmfbjdwajyztcjtbnnwzwqxcdslqgdsdpdzhjt"
          + "qqpsqlyyjzlgnhyzlctcbjtktyczjtqkbpjlgmjzdmcsgpynjzjjyyknhrpwszxmtncszzyxhbyhyzaxywkcjdllckjjtjhgcxdxyjyczbywdlwqcglzgjgq"
          + "rqcczssbcrbcskydznljsqgxssjmycnstztpbdlthzwqqwqtzexnqczgweskssbybstsssjccgbfsdcszlccglllzghzqthcnmjgyzazcmckcstjmmzcqbjy"
          + "gqljyjppldxrgzyxccsnhshgdznlzwzjjctdcbcjxlbfqbczztpqdnhxljcthqwjgylnlszzpcjdscqjhjqkdxypbajyemsmjtzdxlcjyryynhjbngzjkmjx"
          + "ltbsllrtpylcscnxjhllhyllqqzqlxymrcwcxsljmczltzldwdjjllnzggjxpfskygyggbfzpdkmwgscxmsgdxjmcjsdycabxjdlnbcddygskydjtxdjjyxm"
          + "saqzzdzfslqxyjsjzylblxxwxqqzbjzlfbblylwdsljhxjyzjwtdjcyfqzqzzdzsxzzqlzcdzfjhyspympqzmlpplffxjjnzzylsjyyqzfpfzksywjjjhrdj"
          + "zzxtxxglghtdxcskyswmmtcwybazbjkshfhgcxmhfqhyxxyzftsjyzbxyxpzlchmzmbxhzzssyfdmncwdabazlxktcshhxkkjjzjsthygxsxyyhhhjwxkzxc"
          + "sbzzwwhhcwtzzzpjxsnxqqjgzyzawllcwxzfxgyxyhxmkyydwsqmnjnaycyspmjkgwcqhylajjmzxhmmcnzhbhxclxtjpltxyjhdyylttxfszhyxxsjbjyay"
          + "rsmxyplckdlyhlxrlnllstyzyyqygyhhsccsmcctzqxhyqfpyyrpfflfqtntszllzmmwtcqqyzwtllmlmpwmbzssmzrbpdddlqjjbxccsrzqqygwcsxfwzlx"
          + "ccrbtdzmcyggdyqsgtjmwljmymmxyhfbjdgyxccpshxczcsbsjyjgjmpbwaffyfnxhydxzylremzgzcyzsszdlljcsqfzxzkpsxzgxjjgbmyyysnbtylbnlh"
          + "bfzdcyfbmgqrrssszxysgtzqnydzzcdgbjafjbdknzblczszpsgcycjszlmlrzzbzzldlsllysxsqzqlyxzlsgkbrxbrbzcycxzjzeeyfgklzlyyhgysgzlf"
          + "jhgtgwkraajyzkzqtsshjjxdcmzzyjlzyrzdqqhgjzxsszbtkjpbfrtjxllfqwjgslqtymblpzdjtzygbdhzzrbgjhwnjtjxlkscfsmwlsdqysjtxkzscfwj"
          + "lbxftzlljzllqblcqmqqcgczfpbbhzczjlpyygjdtgwdcfczqyyyqysrclqzfklzzzgffsqnwglhjycjjcclqzzyjbjzzbpdccmhjgxdqdgdlzqmfgpsytsd"
          + "yfwwdjzjysxyycjcyhzwpbygxrylybhkjksfxtjjmmckhlltnyymcyxyzpyjjycdycwmdjjkqyrhlyqxpsgtlwycljscbxjyzfnmlrgjjtyzbsyzmsjyjhgf"
          + "zqmsyxrszcwtlrtqzsstkxgqggsptgcznjsgcqcqhmxggztqydjkzdlbzsxjlhyqgggthqscpyhjhhgnygkggcmjzzylcclxqsftgzslllmlcskctbljzzsz"
          + "mmmytpzsxqhjcjyqxyexzqzcpshkzzysxcdfgmwqrllqjrfztlysdctmjcsjjthjnxtnrztzfqrhqgllgcxszsjdjljcytqjtlnyxhszxcgjzyqpylfhdjsb"
          + "pcczhjjjqsjqdybssllcmyttmqtbhjqmnygkynqyqmzgcjkpdcgmyzhqllsllclmholzgdylfzsljcqzlylzcjeshnylljxgjxlyjyyyxnbcljsszcqqcjyl"
          + "lcldjyllzllbnylgqchxyhqoxccqkyjxxhyklksxayqccykkkkcsgyxxyqxygwtjohthxpxxxsslcyeychzzcbwqbbwjqzscszsslzylgdesjzmmymcytsds"
          + "xxscjpqqsjylytzychdjdzywcbtjsycjhcyddjlbdjjsodzyqyskqyxdhhgqjyohdyxwgmmmajdybbbppbcmhcpljzsmtxerxjmhqdstpjdcbssmsssthjts"
          + "lmmtrcplzszmlqdsdmjmqpnqdxcfynbfsdqqyxhyaykqyddlqyyysszbydslntfgtzqbzmchdhczcwfdxtmqqsphqyyxsrgjcwtjtzzqmgwjjrjhtqjbbgwz"
          + "fxjhnqfxxqywyyhyscdydhhqmnmdmfcpbszppzzglmzfollcfwhmmsjzttthlmyffytzzgzyskjjxqyjzqphmbzzlyghgfmshpcfzsnclpbqsnjxzslxjfpm"
          + "tyjygbxlldlxpzjyzjyhhzcywhcylsjexfsszywxkzjlladtmlymqjpwxxhxsktqjezrpxxzghmhwqpwqlyjjqjjzszcfhjlchhnxjlqwzjhbmzyxbdhhypy"
          + "lhlhlgfwlcfyytlhjjcjmscpxstkpnhjxsrtyxxtestjctlsslstdlllwwyhdhrjzsfgxssyczykyhtdhwjslhtzdqdjzxxqgghltzphcsqfzlnjtclzpfst"
          + "pdynylgmjllycqhynsbchylhqyqtmzybbymrfqykjsyslzdyjmpxyyssrhzjnyqtqdfzbwwtwwrxcwhgyhxmkmyyyhmsmzhngcepmlqqmtcwctmhbxjpjjhf"
          + "xyyzsjzhtybmstsyjdtjjqytlhynbyqzlcxcnzwsmylkfjxlwgbypjgtysylymzcktdwlgsmzsylmpwlzwxwqzssaqsyxyrhssntsrapccpwcmgdhhxzdzyf"
          + "jhgzttsbjhgygszysmyclllybtyxhbbzjkssdmalhhycfygmqypjycqxjllljgclzgqlycjcctotyxmtmshllwcgfxymzmklpszzcxhhjyslctyjcyhxsgyx"
          + "ckxlzwpyjpxhjwpjpwsqqxlxsdhmrslzcyzwttcxkystzshbsccstplwsscjchjlcgchssphylhfhhxjsxyllnylszdhzxylsxlmzyhcldyahzcmddyspjtq"
          + "jzlngjpsjswctstszlblmssmnyymjqbjhrcwtyydchqlxapzwbgqybkfcmjwlzllyylszydwhxpsbcmljpscgbhxlqhyrljxyswxhxzlldfhlslymjljyfly"
          + "jycdrjlfsyzfsllcqyqfgjyhyszlylmstdjcyhbzllnwlxxygyyhhmgdhxxhhlzzjzxczzzcyqzfnjwpylcpkpykfmclqkdgxzggwqbdxzzkzfbxxlzxjtpj"
          + "pttbytszzdwslchzhsltjxhqlhyxxxywzyswtmzkhlxzxzpyhgchkjfsyhztjrlxfjcptztwhplyxfcrhxshxkjxxyhzjdxjwylhyhmjtbflkhtxcwhjfwjc"
          + "fpqrxqxcyyyjygrpggsgsyngkchkzdxhflxxhjjbyzwtsxxncyjjymswzjqrmhxzwfqsylzjzgbhynslbgttcsebhxxwxyhhxyxnsqyxmlywrgyqlxbbcljs"
          + "ylpsytjzyhyzawlhorjmksczjxxxyxchcyxryxqjddsjfslyltsffyxlmtyjmjjyyyxltzcsxqzlhzxlwyxzhdnlrxhxjctyhlbrlmbrllaxksllljlyxxly"
          + "crylcjcgjcmtlzllcyzzpzpcyawhjjfybdyyzsepckzdqyqpbpcjpdcyzbdbbcyydycnnpjmtmlrmfmmgwygbsjgygsmdqqqztxmkqwgxllpjgzbqcdjjjfp"
          + "kjkcxbljmswldtqjxldlppbxcwrcqfbfqjczagzgmykbhyyfzykndkzmbpjyspxthlfpnyygxjdbkxnhhjhzjxssrstldxskzysybmxjlxyslbzyslhxjpfx"
          + "pqnbylljqkygzmcyzzymccsldlhzgwfwyxzmwcxtynxjhbyymcysbmhysmydyshqyzchmjjmzcaagcfjbbhplxtylsxsdjgjdhkxxtxxnbhrmlngsltxmrhn"
          + "lxqjxmzllyswqgdlbjhdcgjyqyymhwfwjybbbyjyjwymdpwhxqldygpdfxxbcgjspckrsstzjmslbzzjfljjjlgxzgyxyxlszqyxbexyxhgcxbpldyhwecdw"
          + "wcjmbtxchxyqxllxflyxlljlssfwdpzcmyjclmswtczbchqekcqbwlcgydblqppqzqfjqdjhymmcxtxdrmjwrhxcjzylqxdyynhyyhrslsrsywwzjymtltll"
          + "gtqcjzyabtckzcjyccqljzqxalmzyyywlwdxzxqdlljshgpjfjljhjabcqzdjgthhsstcyjlbswzlxjxrwgldlzrlzqtgsllllzlyxxqgdzhgbdbhzpbrlws"
          + "xqbpfdwofzwhlypcbjccldmbzppzzlcyqxldomzblzwpdwyygdstthcsqsccrsssyslfybfntyjszdfndpdhdqzmbbjxlcmyffgtjjqwftmdpjwfnlbzcmmj"
          + "tgbdzlqlpyfhsymjylsdchdzjwjcctljcldtljjcpddsjdsszybndbjlggjzxsxnlycybjjqycbylzcfzppgkcxzdzbztjjfjsjxzbnzyjqctyjyhtyczhym"
          + "djxttmpxsplzcdwslshxybzgtfmmcjtacbbmgdkwycyzcdszzyhflyctygwhkjyylsjcxgywjcbhlcsnddbtzbsclyzczzssqdllmqyyhfllqllxfdyhabxg"
          + "wnywyypllsdbdblbjcyxjzmlhljdxyyqytdlllbbgbfdfbbbbzzmdpjhgclgmjjpgaehhbwcqxaxhhhzchxyphjaxhlphjpgpzjqcqzgjjzzgzdmqyybzzph"
          + "yhybwhazyjhykfgdpfqsdlzmljxjpgalxzdaglmdgxmwzqytxdxxpfdmmssympfmdmmkxksyzyshdzkjsysmmzzzmsydnzzczxbmlstmzdnmxckjmztyymzm"
          + "zzmsshhdccjemxxkljstgwlsqlyjzllsjssdppmhnlgjczyhmxxhgzcjmdhxtkgrmxfwmckmwkdcksxhmmmfzzydkmsclcmpcgmwspxqpzdsslcjkyxtmlgx"
          + "yahzjgzqmcsnxyhmmpmlkjxmhlmlgmlctkzmjjyszjsyszhsyjzjcdajzybsdqjzgwzkgxfkdmsdjlfwehkzqkjbeypzyszcdwyjffmzjylttdzzefmzlbnp"
          + "plplpbpszalltylkckqzggenqlwagyxydpxlhsxqhwqjkxqclhyxxblyccwlymqyskychlcjnszkpyzkcqzqljbdmdjhlasqlbydwqlwdgbqcryddztjybkb"
          + "wszdxdtnpjdtctqdfxqqmgnxeclstbhpkslctxxlpwydzklzygzcqapllkccylbqmqczqcljslqzdjxldthpzqdljjxzqdjyzhkzljcyqdyjppypqakjyrmp"
          + "cbymcxkllzllfqpylllmbsglcysslrsysqtmxyxqqzbdzrysyztffmzzsmzqhzssccmlyxwtpzgxzjgzgsjsgkddhtqggzllbjdzlcbzhyxyzhzfywxyzyms"
          + "dbzzyjgtsmtfxqyxjscdgslnmdlryzzlryylxqhtxsrtzcgyxbnqqzfhykmzjbzymkbpnlyzpblmcnqyzzzsjzhjctshhyzzjrdyzhnfxglfxslkgjtctssy"
          + "llgzrzbbjzzklpkbczyslxyxbjfbnjzzxcdwlzyjxzzdjjgggrsrjkmsmzjlsjywqshyhqjsxpjztzlsnshrnypjtwchklbsrzlzxwjqxqkysjycztlqzybb"
          + "ybwzjqdwgyzcytjcjxckcwdkkzxsgkdzxwwyyjqyytcytdjlxwkczkklcclgcqqdzlqlcsfqchqhsfsmqzzllbjjzbsjhtsjdysjqjpdlzcdcwjkjzzlpycg"
          + "mzwdjjbsjqzsyzyhhxcpbjydssxdzncglqmbtsfcbfdzdlznfgfjgfsmpsjqlmblgqcyyxbqkdjjqsrfkztjdhczklbsdzcfytplljgjhtxzcsszzxstjygk"
          + "gckgyoqxjplzpbbgtgyjzghzqszlbjlsjfzgkqqjcgyczbzqtldxrjxbsxxpzxhszyclwdxjjhxmfczpfzhqhqmqgkslyhtycgfrzgnqxcgpdlbzcsczqllj"
          + "blhbdcypszppdymtzsgyhckcpzjgsljlnscdsldlxbmsdlddfjmkdjdhzlzxlszqpqpgjllybdszgqlbzlslkyyhzttncjyqtzzfszqztlljtyyllqllqyzq"
          + "lbdzlslyyzymdfszsnhlxznczqzbbwskrfbsyzmthblgjpmczzcstlxshtzcyzlzblfeqhlxflcjlyljqcbzlzjghsstbrmhxzhjzclxfnbgxgtqjcztmsfz"
          + "kjmssnxljkbhsjxntnlzdntlmjjxgzjyjczxyhyhwrwwqnztnfjscpzshzjfyrdjsfszjzbjfzqzchzlxfxsbzqlzsgyftzdcszxzjbqmszkjrhyjzcgbjkh"
          + "chgtjkjqglxbxfgtrtylxjxgdtsjxhjzjjcmzlcqsbtxhqgxtxxhxftsdkfjhzyjfjxrzcdlllcqsqqzqwqxswqtwgwbzcgzllqzbclmqqtzgzxzxljfrmyz"
          + "flxysqxxjkxrmjdcdmmyxbsqbhgcmwfwtgmxlzbgytgzyccddyzxswgxyjyznbgpzjcqsyxsjrtfyzgrhztxszzthcbfclsyxzlzqmzlmplmxzjssflbysmy"
          + "qhxxzxrxsqzzzsslyflczjrcrxhhzxqydshjsjjhzcjjbcynsysrjbqlpxzqpymlxzkyxlxcjlcycxxzzlldllljjyhzxgyjwkjrwyhcpsgnrzlfzwfzznsx"
          + "gxflzsxzzzbfcsyjdbrjkrdhhgxjljjtgxjxxstjtjxlyxqfcsgswmsbctlqzzwlzzkxjmltmjyhsddbxgzhdlbmyjfrzfcgclyjbpmlysmsxlszjqqhjzfx"
          + "gfqfqbpxdgyyqxgztcqwyltlgwsgwhwlfsfgzjmgmgbgtjfsyzzgzyzaflsspmlbflcwbjzcljjmzlpjjlymqdmyyyfbgygqzglyzdxqyxrqqqhsxyyqqygj"
          + "tyxfsfsllgnqcygycwfhcccfxbylypllzqxxxxxkqhhxshjdcfdsczjxcpzwhhhhhapylqalpqafyhxdyllkmzqgggddesrnndltzgchybpcsqjjhclljtol"
          + "njpzljlhymheydydsqycddhgzpndzclzywllznteytgxlhslpjjbdgwxpcdntjcklkclwkllcasstknzdnqjttlynzssysszzryljqkcgdhhcrxrzydgrgcw"
          + "cgzhfffpfjfzynakqgywyqpqxxfkjtszzxswzddfbbqtbgtzfznpzfpzxzpjszbmqhkcyxyldkljnypkyghgdzjxxeahpnzgctzcmxcxmmjxnkszqnmnlwbw"
          + "wxjjyhclstmcsjtjjxxtpctpdtnnpglllzsjlspblpgqcdtnjnlyyrszffjfqwdpgzdwmrdcclodaxnssnyzrestyjwjyjdbcfxnmwttbxlwstszgybljpxg"
          + "lboclhpcbjftmxzljylzxcltpnclcgxtfzjshcyxsfyszdkntlbyjcyjglstgqcbxnwzxbxklylhzlqzlnzcqwgzlgzjncjgcmnzzgjdzxtzjxycyycqxjyy"
          + "xjjxsssjsrssttppghtcsxwzdcsyfptfbchfbblzjclzzdbxgcxlhfxkfzflsyltywbmnjhszbmddbcysccldxycddqlyjjhmqllcsgljjsyfpyyccyltjan"
          + "tjjpwycmmgqyysxdxqmzhszxbftwwzqswqrfkjlzjqqyfbrxjhhfwjgzyqacmyfrhcyybyqwlpexcczstyrltsdmqlykmbbgmyyjprknnbbsxyxbhyzdjdng"
          + "hpmfsgbwfzmfqmmbcmzzcjjlcnyxyqgmlrygqccyxzlwdgcjcggmcjjfyzzjhycfrrcmtzqzxhfqgtjxccjeaqqrjthpljlszdjrbcqhjdzrhxlyxjsymhzy"
          + "dwldfryhbbydtssccwbxglpzmlzztqsscpjmmxjcsjytycghycjwynsxlfemwjnmkllswtxhyyygcmmcwjdqdjzglljwjnkhpzggflccsczmcbltbhbqjxqd"
          + "jpdjztghglfqywbzyzjltstdhqhctcbchflqmpwdshyysjgcnztjtlbypbpdyyyxsqkxwyyflxxncwcxybmaelykkjwzzzbrxyaqjfljpfhhhytzzxrgqjmh"
          + "spgdzjwbwpjhzjdyjcqwzkthxsqlzyymysdzgrxckkhjlwpysyscsyzlnmlqsyljxbcxtlhdqzpcycykpppnsxfyzjjrcemhszmsxlxglrwgcstlrsxbygbz"
          + "gztcpldjlslylymttmtzpalcxpojtjwtcyyjlblxbzlqmyljbghdslssdmxmbdczsxwhamlczcpjmcnhjyjnsygchskqmczqdllkablwjqsfmocdxjrrlyqz"
          + "hjmybyqlyhetfjzfrfksryxfjdwdsxxlwsqjyslyxwjhsnlxyaxhbhawhhjcxlmyljcsqlkydztxbzsxfdxgxsjkhsxxybssxdpwncmrptqzczenygcxqfjy"
          + "kjbdmljcmqqxloxslyxxlylljdzbtymhbfsttqqwlhogyblzzalzxqlhzerrqhlstmypyxjjxmqsjpnbryxyjllyqylthylqyfmlkljdmllhfzwkzhljmlhl"
          + "jkljstlqxylmbhhlnlsxqchxcfxxlhyhhjgbyzzkbxscqdjqdsxjzyyhzhhmgsxcsymxfebcqwwrbpyyjqtyqcyjyqqzyhmwffhgzfrjfcdpxndqyzpcykhj"
          + "lfrzgppxzdbbgzqstlgdgylcqmgchhmfywlzyxkjlxpjhsywmqqgqzmlzjnsqxjqsyjtcbehsxfszpxzwfllbcyyjdytdthwzsfjmqqyjlmqxxlldttkhhyb"
          + "fpwdyysqqrnqwlgwdebzwcyygcdlkjxtmxmyjsxhybrwfymwfrxyqmxysctzztfykmldhqdxwyqnlcryjtlpsxcxywlsprrjwxhqyphtydnxhgmmywytzcsq"
          + "mtssccdalwztcpqpyjllqzyjswxwzzmmglmxclmxczmxmzsqtzppjqblpgxjzhfljjhycjsrxmcxsccdlxsyjdcqcxslqyclzxlzzxmxqrjmhrhzjphmfljl"
          + "mlclqnldxzlllfypngjysxcqqdcmqjzzxhnpnxzmekmxxykyqlxsxtljxyhwdcwdzhqyybgybcyscfgfsjnzdyzzjzxqzrqjjymcanhrjtldbpyzbstjkxxz"
          + "ypbdwfgzzrpymtngxzqbyxmbbfcckrjjjmjegrzgyclkxzdxkknsjkcljspgyyzlqqjybzssqlllkjxcbktylcccdblspffglgydtzjqqggkqttfcxbdkdxx"
          + "hybbfytyybclpdytgdhryrnjcptcsnyjqhklllzslydxxwbcjqsbxbfjzjcjczfbxxbrjlazgcsnclbjdstblfrzddwsbxbcllxxlzdjzsjpylyxxybtfffb"
          + "hjjjgbygjpmmmmssczjmtlyzjxswxtyledqpjmygqzjgdjlqjwjqllsjgjgygmscljjxdtygjqjqjcjzcjgdzdshqgsjggcjhqxsnjlzzbxhsgzxcxyljxyx"
          + "yydfqqjhjfxdhctxjdrxysqtjxyefyyssyxjxncyzxfxcsyszhyyschshxzzzgzzzgfjdldylnpzgyjyztyqzpbxqbdztzczyxxyhhscxshcggqhjhgxwsct"
          + "mzmehyxgebtylzkkwytjzrclekxstdbcykqqsayxcjxwwgsbhjszsdhcsjkqcxswxfltynydpzcczjqtzwjqdzzzqzljchlsbhpydxpsxshhezdxfptjqyzz"
          + "xhyaxncfzyyhxgnqmywxtzsjpkhhgymsmxqcxtsbcqsjyxxtyylybcqlmmszmjzzllcogxzaajzyhjmchwcxzsxzdzxleyjjzjbhzwzzsqtzpsxztdsxjjjl"
          + "nyazphhyysrnqdthzhayjyjhdzxzlswclybzyecwcycrylcxnhzydzydyjdfrjjhtrsqtxyxjrjhojynxelxsfsfjzghpzsxzszdzcqzbyyklsgsjhczshdg"
          + "qgxyzgxchxcjwyqwgyhksseqzzndzfkwyssdclzstsymcdhjxxyweyxczaydmpxmdsxybsqmjmzjmtzqlpjyqzcgqhxjhhhxxhlhdldjqcldwbsxfzzyysch"
          + "tytyybhecxhjkgjfxbhyzjfxbwhbdzfyzbcapnpgnydmsxhkhhmamlnbyjtmpxyjmcthjbzyfcgtyhwphftgzzezsbzegpbmdskftycmhbllhgpzjxzjgzjy"
          + "xzsbbqsczzlzccstpgxmjsftcczjzdjmcybzlfcjsazfgszlybcwzzbyzdzypswyjgxzbdsysxlgzbzfygczxbzhzftpbgzgejbstgkdmfhyzzjhzllzzgjq"
          + "zlsfdjsscbzgpdlfzfzszyzyzsygcxsntxchczxtzzljfzgqsqqxzjqccccdjcdxzjyqjcchcztdlgscxzsyjjqtcclqdqztqchqqjztezzzpbwkdjfcjfzt"
          + "ypqyqctyjlmbdktjcpqzjtzfbjsbnjlgyjdxjdzqkzgqkxclbzjtcjdqbxdjjjstcjnqbxcmslyjcqmtjqwwcjjnjnlllhjcwqtbzqyczczpzzdzyddcyzdz"
          + "ccjttjfzdprntctjdcqtqzdtjnplzbcllctdsxkjzqdpzlbzrbtjdcxfczdbccjjltqqpldcgzdbbzjcqdcjwynllzyzccdwllxwzlxrxntqjczxkjlsgdfq"
          + "tddglrlajjtklymkqlltzytdyycygjwyxdxfrskstctenqmrkqzhhqkdldazfkypbggpzfebzzykyqspegjjglkqzzzslysyhqzwfqznlzzlzhwcgkypqgnp"
          + "gblplrrjyxcccgyhsfzfybzyykgzxyljczwxxzjzblfflgskhyjzeyjhlpllllcygxdrzelrhgklzzyhzlyqszzjzqljzflnbhgwlczcfjwspyxzlzlxgccp"
          + "zbllcxbbbbxbbcbbcrnnzczyrbfsyldcgqyyqxygmqzwtzydyjhyfwdehzdjywlccntcyjjcdedpzdztstqjhdymbjnyjzlxtsstphndjxxbyxqtzqddtjtd"
          + "yztgwscszqflshlglbcjbhdlyzjyckwtydylbnydsdsycctyszyyebgexhqddwnygyclxtdcystqmygzasccszzddlcclzrqxyyeljsbymxshztembbllyyl"
          + "lytdqyshymrqxkfkbfxnxsbychxbwjyhtqbpbsbwdzylkgzskyghqzjhhxjxgnljkzlyycdxlfwfghljgjybxqlybxqpqgztzplncybxdjyqydymrbesjyyh"
          + "kxxstmxrczzywxyhybmcflyzhqyzmqxdbxbzwzmslpdmyskfmzklzcyjyczlhxfzlydqzpzygyjyzmdxdzfyfyttqtzhgspczmlccytzxjcytjmkslpfhysn"
          + "wllytpzctzzcktxdhxxtccyfksmqccyyazhtjpcylzlyjbjxtpnyljyynrxcylmmnxjsmybcsysslzylljjqyldzdpqbfzzblfndsqkczfywhgqmrdsxycyt"
          + "xnqqjzyypfcxtyqfbnxejdgyqbxrcnfyyqbghyjdyzxgrhtkyleqdzntsmgklbcgbpyszbydjzsstjqstxzbhbszsbzczptqfzmqflypybbjgszmnndjmtsy"
          + "skkbjtxhjcegbsmhyjzcxtmljyxrzzqscxxqpyzhmkyxxxjcljprmyygadyskqlsndhrskqxzxztcghydlmlwxybwsycdbhjhjfcwztjhytkzlxqshlyczjx"
          + "emplprcgltbzztlzjcyjgdtclklpllqpjmzpapxyzlaktkdwczzbnzcxdyqzjyjgmctxldgcszlmlhbglkfwnjzhdxphlfmkydlgxdtwzfrjejztzhydxyks"
          + "hwfzcqshknmqqhtzhymjdjskhxzjzbzzxympagjmctbxlsklyynwrtsqgscbpdbsgzwyhtlkssswgzzlyytnxjgmjszsxfwnlsoztxgxlsammlbwldszylak"
          + "qcqctmycfjbslxclzjclxxksbjqclhjphqplsxsckslnhpsfqqytxjjzlqldxzjjzdyydjnzptfcdskjfsljhylzsqzlbtxydgdjfdbyazxdzhzjnhhqbykn"
          + "xjjqczmlljzkspldsclbblzklelxjlbjycxjxgcnlcqplzlznjtzljgyzdzpltqcssfdmnycxgbtjdcznbgbqyqjwgkfhdnbyqzqgbkpbbyzmtjdytblsqmb"
          + "sxtbnpdxklemyycjynzdtldykzzxddthqshdgmzsjycctayrzlpwltlkxslzcggexclfxlkjrtlqjaqzncmbqdkkcxglczjzxjhptdjjmzqykqsecqzdshha"
          + "dmlzfmmzbgntjnnlgbyjbrbtmlbyjdzxlcjlpldlpcqdhlhzlycblcxccjadjlmzmmsshmybhbskkbhrsxxjmxsdznzpxlbbrhgggfchgmsklltsjyycqlcs"
          + "kywyyhywhbhqywbawykqldqftmtkhqcgdqktgphxhcpdhtwtmssyhbwcrwxhjmkmzngwtmlkfghkjyldyycxwhyeclqhkqhttqkhfzldxqwyzyydesbpkyrz"
          + "pjfyyzjceqdzzdlattbbfjllcxdlmjsdxegygsjqjcfbxsszpdyzcxdnyxpfzydlyjccpltxlsxyzyrxcyysdylwwndsahjsygyhgywwaxtjzdaxysrltdps"
          + "saxfnejdxyzhlxlllzhzsjnyqyqqxyjghzgjcyjchzlycdshhsgczyjxcllnxzjjyyxnfsmwfpylcyllabwddhwdxjmcxztzpmlqzhsfhzynztlldywlslxh"
          + "ymmylmbwwkyxyadtxylldjpybpwfxjmmmllhafdllyflbhhhbqqjtzjcqjldjtffkmmmbythygdcqrddwrqjxnbysnmzdbyytbjhpybygtjxaahgqdqtmbst"
          + "qjkbtzbkjlxrbeqqhqmjjbdjytgtbxpgbktlgqxjjjcdhxqdwjlwrfmqgwqhckryswgbtgygbwhdwdwrfhwytjjxxxjyzyslphyypayxhydqkxshxyxgskqh"
          + "ywbdddpplcjlhqeewxksyykdbpltjtpkjltcyyhhjttpltzzcdlthqkcjqysteeywkyzyxxyysddjkllpwmcyhqgxyhcrmbxpllnqydqhxsxxwgdqbshyllp"
          + "jjjthyjkyphthyyktyezyenmdshlcrpqfdgfxzbsbtljxsjbswyysksflxlpplbbblbsfxfyzbsjssylpbbffffsscjdstzsxtryjcyffcyzyzbjtbctsbsd"
          + "hrtjjbytcxyjeylxcbnebjdsyxyhgsjzbxbydfzwgenyhhthjhhtfwgcstbgxklstywmtmbyxjskzscdyjrcytwxzfhmymcxlznsdjtttxrycfyjsbsdyerx"
          + "hljxbbdeynjghxgckgscymblxjmsznskgxfbnbbthfjaafxyxfpxmyfhdttcxzzpxrsywzdlybbjtyqwqjpzypzjznjpzjlztfysbttslmptzrtdxqsjehbz"
          + "yjzdhljsqmlhtxtjecxslzzspktlzkqqyfsygywpcpqfhqhytqxzkrsgtgsjczlptxcdyyzssqzslxlzmacbcqbzyxhbsxlzdltcdjtylzjyytpzylltxjsj"
          + "xhlbmytxcqrblzssfjzztnjydxmyjhlhpblcyxqjqqkzzscpzkswalqsblcczjsxgwwwygyatjbbctdkhjhkgtgpbkqyslbxpbckbmllxdzstbklggqkqlsb"
          + "kkdfxrmdkbftpzfrtbbmferqgxkjpzsstlbztpszqzsjdhljqlzbpmsmmsxlqqnhknblrddnhxdhddjcyygyfxgzlgsygmqqgkhbpmxyxlytqwlwgcpbmqxc"
          + "yzydrjbhtdjyeqshtmjsbyblwhlzffnypmhxqhpltbqpfbjwjdbygpnxtbfzjgsdddjshxeawzzylltyqbwjkgxghlfkxdjtmszsqynzggswqsphtlsskmcl"
          + "zxyszqqxncjdqgzdlfnykljcjllzlmzznhydsshthxzlzjbbhqzwwycrdhlyqqjbeyfsjxthsrxwqhwpslmssgzttygyqqwrslalhmjtqjsmxqbjjzjxzyzk"
          + "xbyqxbjxshzssfglxmxzxfghkzssggslclsarjxhslllmzxelglxydjytlfbhbpnlyzfbbhptgjkwetzhkjjxzxxglljlstgshjjyqlqzfkcgnndjsszfdbc"
          + "twwseqfhqjbsaqtgypjlbxbmmywxgslzhglzgnyfljbyfdjfrgsfmbyzhqffwqsyfyjjphzbyyzffwodjrlmftmlbzgycqxcdjygzyyyyhytxdwegazyhxjl"
          + "zythlrmgrxxzclhneljjthtbwjybjjbxjjtjteekhwsljplpsfazpqqbdlqjjtyyqlyzkdksqjyyqzldqcgjjyzjsycmraqthtejmfctyhybkmhyzwjdcfhy"
          + "yxwshctxrljgqshccyyyjltkttytmxgtcjtzayyoczlylbszywjytsjyhbyshfjlygjxxtmzyyltxxypslxyjzyzyybnhmymdyylblhlsyygqllnjjymsoyc"
          + "bzgdlyxylcqyxtszegxhzglhwbljgeyxtwqmakbpqcgyshhegqcmwyywljyjhyyzlljjylhzyhmgsljljjcjjyclycjbcpzjzjmmylcjlnqljjjlxyjmlszl"
          + "jqlycmmhcfmmfpqqmfxlqmcffqmmmmhmznfhhjgtthhkhslnchhyqdxtmmqdcydyxyqmyqylddcyyyzazdcymzydlzfffmmycqcwzzmabtbyctdmndzggdft"
          + "ypcgqyttssffwbdtzqssystwjjhjytsxxylbyqhwwhxhzxwznnqzjzjjqjccchyyxbzszcyjtllcqxynjycyycynzcqyyoewyczdcjycchyjlbtzyycqwlpg"
          + "pyllgkdldlgkgqbgychjxy";
    }
}
