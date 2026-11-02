namespace Instrument.Constants;

public class Commands
{
   public const string Source = ":source";
   public const string Sense = ":sence";
   public const string Output = ":output";
   public const string Trigger = ":triger";

   #region 通用

   public const string ReadInd = "*IND?";
   public const string Rest = ":RST";
   public const string Version = ":getSoftVersion";

   #endregion

   #region 源表控制

   public const string SetSourceVolMode = ":voltage:mode";
   public const string GetSourceVolMode = ":voltage:mode?";
   public const string SetSourceVolRange = ":voltage:range";
   public const string GetSourceVolRange = ":voltage:range?";
   public const string SetSourceVolLevel = ":voltage:level";
   public const string GetSourceVolLevel = ":voltage:level?";
   public const string SetSourceCurMode = ":current:mode";
   public const string GetSourceCurMode = ":current:mode?";
   public const string SetSourceCurRange = ":current:range";
   public const string GetSourceCurRange = ":current:range?";
   public const string SetSourceCurLevel = ":current:level";
   public const string GetSourceCurLevel = ":current:level?";

   public const string SetSourceFuncShape = ":function:shape";
   public const string GetSourceFuncShape = ":function:shape?";
   public const string SetSourceFunc = ":function";
   public const string GetSourceFunc = ":function?";
   public const string SetSourceVolStart = ":voltage:start";
   public const string GetSourceVolStart = ":voltage:start?";
   public const string SetSourceVolStop = ":voltage:stop";
   public const string GetSourceVolStop = ":voltage:stop?";
   public const string SetSourceVolStep = ":voltage:step";
   public const string GetSourceVolStep = ":voltage:step?";
   public const string SetSourceCurStart = ":current:start";
   public const string GetSourceCurStart = ":current:start?";
   public const string SetSourceCurStop = ":current:stop";
   public const string GetSourceCurStop = ":current:stop?";
   public const string SetSourceCurStep = ":current:step";
   public const string GetSourceCurStep = ":current:step?";

   public const string SetSourcePulseWidth = ":pulse:width";
   public const string GetSourcePulseWidth = ":pulse:width?";
   public const string SetSourcePulseDelay = ":pulse:delay";
   public const string GetSourcePulseDelay = ":pulse:delay?";
   public const string SetSourceSweepPoints = ":sweep:points";
   public const string GetSourceSweepPoints = ":sweep:points?";
   public const string SetSourceDelay = ":delay";
   public const string GetSourceDelay = ":delay?";

   public const string SetSourceCapacitor = ":capacitor:value";
   public const string SetSeepType = ":sweep:type";
   public const string SetSeepLogAsymptote = ":sweep:asymptote";

   public const string SetSourceInitialize = ":initialize";
   public const string SetSourceLoopCompensation = ":loop:compensation";
   public const string GetSourceLoopCompensation = ":loop:compensation?";

   #endregion


   #region 测量配置类

   public const string SetSenseVolNplCycles = ":voltage:nplcycles";
   public const string GetSenseVolNplCycles = ":voltage:nplcycles?";
   public const string SetSenseVolRange = ":voltage:range";
   public const string GetSenseVolRange = ":voltage:range?";
   public const string SetSenseCurNplCycles = ":current:nplcycles";
   public const string GetSenseCurNplCycles = ":current:nplcycles?";
   public const string SetSenseCurRange = ":current:range";
   public const string GetSenseCurRange = ":current:range?";
   public const string SetSenseCurPortLevels = ":current:protection:level";
   public const string GetSenseCurPortLevels = ":current:protection:level?";
   public const string SetSenseVolPortLevels = ":voltage:protection:level";
   public const string GetSenseVolPortLevels = ":voltage:protection:level?";
   public const string GetSenseCurPortTrip = ":current:protection:tripped?";
   public const string GetSenseVolPortTrip = ":voltage:protection:tripped?";
   public const string SetSenseIntegrationeStart = ":integration:start";
   public const string GetSenseIntegrationeStart = ":integration:start?";
   public const string SetSenseIntegrationeWidth = ":integration:width";
   public const string GetSenseIntegrationeWidth = ":integration:width?";
   public const string SetSenseSampleInterval = ":sample:interval";
   public const string GetSenseSampleInterval = ":sample:interval?";

   #endregion

   #region 输出指令

   public const string SetOutputState = ":state";
   public const string GetOutputState = ":state?";
   public const string SetOutputMode = ":smode";
   public const string GetOutputMode = ":smode?";
   public const string InitiateImmediate = ":initiate:immediate";
   public const string Abort = ":abort";
   public const string Read = ":read";
   public const string SetTriggerCount = ":count";
   public const string GetTriggerCount = ":count?";
   #endregion

   #region 触发命令

   public const string SetTriggerSource = ":source";
   public const string GetTriggerSource = ":source?";
   public const string SetTriggerOutputSelect = ":select";
   public const string GetTriggerOutputSelect = ":select?";
   public const string SetTriggerOutputTime = ":time";
   public const string GetTriggerOutputTime = ":time?";
   public const string SetTriggerOutputDelay = ":output:delay";
   public const string GetTriggerOutputDelay = ":output:delay?";
   public const string SetTriggerInputDelay = ":input:delay";
   public const string GetTriggerInputDelay = ":input:delay?";
   public const string SetTriggerMap = "control_set:trigmap";
   public const string SetTriggerPolarity = ":polarity";

   public const string SetTriggerDelay = ":delay";
   public const string GetTriggerDelay = ":delay?";

   #endregion

   public const string GetHexData = ":fetch";
   public const string GetLastData = ":read";
   public const string PowerProtect = ":diagnostic:circuitprotection:status?";
   public const string Disable = ":disable";
}