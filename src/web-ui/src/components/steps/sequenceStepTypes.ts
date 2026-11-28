import type { ParameterBinding } from '../parameters/types';
import type {
  CommandOutcomeExpectedState,
  CommandStepOutcomeExpectedState,
  ParameterConditionOperator,
  SequenceCommandReference,
  SequencePrimitiveActionPayload,
} from '../../types/sequenceFlow';
import type { IfStepEntry, LoopStepEntry } from '../../types/stepEntry';

export type RescheduleOption = 'AtQueueStart' | 'OncePerRun' | 'Timer' | 'EveryStep' | 'Cancel';

export type SequenceStep = {
  id: string;
  stepId: string;
  /** Authored display name; preserved verbatim so editing a step here does not strip other labels. */
  label?: string;
  stepType: 'Action' | 'Loop' | 'Break' | 'If';
  actionType: 'command' | 'WaitForImage' | 'reschedule-self' | 'primitive';
  commandId: string;
  commandReference?: SequenceCommandReference;
  /**
   * The action dispatched inline, for a step that is not a command invocation and has no dedicated
   * editor of its own (feature 078). Carried through untouched apart from the slots edited here.
   */
  primitiveAction?: SequencePrimitiveActionPayload;
  waitReferenceImageId: string;
  waitConfidence: string;
  waitTimeoutMs: string;
  /** Feature 175: what ends the wait. `absent` waits until the image is gone. Default `present`. */
  waitUntil?: 'present' | 'absent';
  /** Feature 175: consecutive captures without the image, as typed. Empty means the default (2). */
  waitAbsentCaptures?: string;
  conditionType: 'none' | 'imageVisible' | 'commandOutcome' | 'commandStepOutcome' | 'matchedImage' | 'parameter';
  conditionNegate: boolean;
  /** Feature 193: the name of the sequence parameter (conditionType parameter). */
  parameterName?: string;
  /** Feature 193: the operator of the parameter condition. */
  parameterOperator?: ParameterConditionOperator;
  /** Feature 193: the value as typed. The save sends a number for a number parameter and a whole number. */
  parameterValue?: string;
  imageId: string;
  minSimilarity: string;
  outcomeStepRef: string;
  expectedState: CommandOutcomeExpectedState;
  /** Feature 167: the order of the step inside the command, as typed (conditionType commandStepOutcome). */
  stepOutcomeOrder?: string;
  /** Feature 167: the state of the step inside the command; empty means no state is chosen. */
  stepOutcomeState?: CommandStepOutcomeExpectedState | '';
  loopEntry?: LoopStepEntry;
  ifEntry?: IfStepEntry;
  /**
   * Values bound for the invoked command's parameters (feature 078); meaningful only when
   * `actionType === 'command'`. A binding with a null value means "inherit", which is the default
   * for every row, so the common case needs no configuration at all.
   */
  parameterBindings?: ParameterBinding[];
  // Self-reschedule action fields (feature 065); only meaningful when actionType === 'reschedule-self'.
  rescheduleOption?: RescheduleOption;
  rescheduleTimerMode?: 'relative' | 'timeOfDay';
  rescheduleTimerRelativeOffset?: string;
  rescheduleTimerTimeOfDay?: string;
};

export const RESCHEDULE_OPTIONS: ReadonlyArray<{ value: RescheduleOption; label: string }> = [
  { value: 'AtQueueStart', label: 'At Queue Start' },
  { value: 'OncePerRun', label: 'Once Per Run' },
  { value: 'Timer', label: 'Timer' },
  { value: 'EveryStep', label: 'After Every Step' },
  { value: 'Cancel', label: 'Cancel pending booking' }
];
